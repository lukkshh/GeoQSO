using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Serilog;

namespace GeoQSO.App;

public partial class LogbookViewModel(LogDatabase database, PreferencesStore store, TimeProvider clock, ICallsignLookup resolver, DirectoryLookup directories, ContactSearch contactSearch, IElevationService elevationService) : ObservableObject
{
    private readonly ICallsignLookup lookup = resolver;
    private readonly DirectoryLookup directoryLookup = directories;
    private const int PageSize = 150;
    private int offset;
    private bool hasNext;
    private string sortColumn = nameof(Qso.StartUtc);
    private bool sortAscending;
    [ObservableProperty] private int resultCount;
    [ObservableProperty] private bool hasFilters;
    public IReadOnlyList<Qso> DashboardRows => HasFilters ? Rows : Recent;
    public int DashboardCount => HasFilters ? ResultCount : Recent.Count;

    partial void OnRowsChanged(IReadOnlyList<Qso> value) => OnPropertyChanged(nameof(DashboardRows));
    partial void OnRecentChanged(IReadOnlyList<Qso> value)
    {
        OnPropertyChanged(nameof(DashboardRows));
        OnPropertyChanged(nameof(DashboardCount));
    }
    partial void OnResultCountChanged(int value) => OnPropertyChanged(nameof(DashboardCount));
    partial void OnHasFiltersChanged(bool value)
    {
        OnPropertyChanged(nameof(DashboardRows));
        OnPropertyChanged(nameof(DashboardCount));
    }

    [RelayCommand]
    private void ClearSearch() => Search = "";

    public Task SortContactsAsync(string column, bool ascending)
    {
        sortColumn = column;
        sortAscending = ascending;
        offset = 0;
        return QueryAsync();
    }
    private CancellationTokenSource? searchRequest;
    private CancellationTokenSource? historyRequest;
    private ContactTiming? timing;
    private LoggingPreferences preferences = new();
    public StationEditor Station { get; } = new();
    public string StationCallsign => preferences.Station.Callsign;
    public bool NeedsStationLocation => preferences.Station.Location is null;
    public bool ShowStationSetup => !preferences.StationSetupSeen;
    [ObservableProperty] private string theme = LoggingPreferences.DefaultTheme;
    private Task preferenceWrite = Task.CompletedTask;
    public bool ThemeChangeAllowed => !Busy;

    partial void OnThemeChanged(string value)
    {
        var choice = GeoTheme.Normalize(value);
        if (choice == GeoTheme.Normalize(preferences.Theme)) return;
        preferences = preferences with { Theme = choice };
        GeoTheme.Apply(choice);
        _ = GuardAsync(() => PersistPreferencesAsync(preferences), "ThemeSaveFailed");
    }

    private Task PersistPreferencesAsync(LoggingPreferences snapshot)
    {
        var prior = preferenceWrite;
        return preferenceWrite = WriteAfterAsync(prior, snapshot);
    }

    private async Task WriteAfterAsync(Task prior, LoggingPreferences snapshot)
    {
        try { await prior; }
        catch (Exception) { /* The caller of the previous write reports its failure. */ }
        await Task.Run(() => store.Write(snapshot));
    }
    [ObservableProperty] private string directoryProvider = "Offline";
    [ObservableProperty] private string directoryUsername = "";
    public Func<string>? ReadDirectorySecret { get; set; }
    public Action? ClearDirectorySecret { get; set; }

    public async Task DismissSetupAsync(bool configure)
    {
        if (configure) Page = 3;
        preferences = preferences with { StationSetupSeen = true };
        await GuardAsync(() => PersistPreferencesAsync(preferences));
    }

    private TimeZoneInfo LocalZone =>
        Station.TimeZones.FirstOrDefault(zone => zone.Id == preferences.Station.TimeZoneId) ?? TimeZoneInfo.Local;
    private Qso baseline = new();
    private bool sentManual;
    private bool receivedManual;
    private bool completed;
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss";
    public event Action? FocusCallsign;
    public event Action? FocusSearch;
    public Func<bool>? ConfirmDiscard { get; set; }
    public Func<bool>? ConfirmDelete { get; set; }
    [ObservableProperty] private string startText = "";
    [ObservableProperty] private string endText = "";
    [ObservableProperty] private string durationText = "—";
    [ObservableProperty] private string localContactTime = "";
    [ObservableProperty] private bool startLocked = true;
    [ObservableProperty] private bool endLocked = true;
    [ObservableProperty] private string selectedLanguage = "ka-GE";
    partial void OnSelectedLanguageChanged(string value)
    {
        var language = Localization.SupportedLanguage(value);
        if (language == Localization.SupportedLanguage(preferences.Language)) return;
        preferences = preferences with { Language = language };
        Localization.Apply(language);
        NotifyLocation();
        OnPropertyChanged(nameof(StartHint));
        OnPropertyChanged(nameof(EndHint));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(DirectoryStatus));
        OnPropertyChanged(nameof(LocationError));
        OnPropertyChanged(nameof(PickError));
        Station.RefreshLanguage();
        _ = GuardAsync(() => PersistPreferencesAsync(preferences), "LanguageSaveFailed");
    }
    [ObservableProperty] private bool quickLogging;
    [ObservableProperty] private bool showLocalTime;
    [ObservableProperty] private string digitalReport = "";
    public string StartHint => Text(StartLocked ? "UnlockTimestamp" : "LockTimestamp");
    public string EndHint => Text(EndLocked ? "UnlockTimestamp" : "LockTimestamp");
    public string CalculatedBand => QsoRules.BandFor(Draft.Frequency);
    public bool IsEditingHistory => Draft.Id != 0;
    public bool CanEditDraft => !Busy && !completed;
    public bool IsDirty => !completed && (Draft != baseline || InvalidFrequency || InvalidPower || !StartLocked || !EndLocked ||
        HasInputErrors?.Invoke() == true);
    public bool HasPendingExit => IsDirty || (!completed && Draft.Id == 0 && timing?.HasStarted == true);

    public string Callsign
    {
        get => Draft.Callsign;
        set
        {
            var normalized = value.Trim().ToUpperInvariant();
            if (normalized.Length > 0 && timing is { HasStarted: false })
            {
                timing.Begin();
                UpdateTiming();
                SaveCommand.NotifyCanExecuteChanged();
            }
            if (Draft.Callsign == normalized) return;
            Draft.Callsign = normalized;
            InvalidCallsign = false;
            lastLookupCall = "";
            CallsignLocationChanged(normalized);
            OnPropertyChanged();
            QueueHistory(normalized);
        }
    }

    [ObservableProperty] private string frequencyText = "";
    [ObservableProperty] private bool invalidFrequency;
    [ObservableProperty] private bool invalidCallsign;
    [ObservableProperty] private bool invalidMode;
    [ObservableProperty] private bool invalidTimestamp;

    [ObservableProperty] private string powerText = "";
    [ObservableProperty] private bool invalidPower;

    partial void OnPowerTextChanged(string value)
    {
        var empty = string.IsNullOrWhiteSpace(value);
        var valid = RadioInput.TryDecimal(value, out var watts) && watts is >= 0 and <= 1_000_000;
        Draft.Power = valid ? watts : null;
        InvalidPower = !empty && !valid;
    }

    partial void OnFrequencyTextChanged(string value)
    {
        Draft.Frequency = RadioInput.TryDecimal(value, out var frequency) ? frequency : 0;
        InvalidFrequency = value.Length > 0 && QsoRules.BandFor(Draft.Frequency).Length == 0;
        OnPropertyChanged(nameof(CalculatedBand));
    }

    public string OperatingMode
    {
        get => Draft.Mode;
        set
        {
            Draft.Mode = value;
            InvalidMode = false;
            OnPropertyChanged();
            if (Draft.Id != 0 || completed) return;
            ApplyReports();
        }
    }

    public string RstSent
    {
        get => Draft.RstSent;
        set { Draft.RstSent = value; sentManual = true; OnPropertyChanged(); }
    }

    public string RstReceived
    {
        get => Draft.RstReceived;
        set { Draft.RstReceived = value; receivedManual = true; OnPropertyChanged(); }
    }

    private void ApplyReports()
    {
        var report = preferences.ReportFor(Draft.Mode);
        if (!sentManual) { Draft.RstSent = report; OnPropertyChanged(nameof(RstSent)); }
        if (!receivedManual) { Draft.RstReceived = report; OnPropertyChanged(nameof(RstReceived)); }
    }

    [ObservableProperty] private Qso draft = new() { StartUtc = DateTime.UtcNow };
    [ObservableProperty] private IReadOnlyList<Qso> rows = [];
    [ObservableProperty] private IReadOnlyList<Qso> recent = [];
    [ObservableProperty] private IReadOnlyList<Qso> history = [];
    [ObservableProperty] private int page;
    [ObservableProperty] private int total;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))] private string statusKey = "";
    public string Status => Text(StatusKey);
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string country = "";
    [ObservableProperty] private string band = "";
    [ObservableProperty] private string mode = "";
    [ObservableProperty] private DateTime? from;
    [ObservableProperty] private DateTime? to;
    [ObservableProperty] private string utcClock = "";
    [ObservableProperty] private string localClock = "";
    [ObservableProperty] private bool busy;

    public Func<bool>? HasInputErrors { get; set; }
    public string[] Modes { get; } = ["SSB", "USB", "LSB", "CW", "AM", "FM", "FT8", "FT4", "RTTY", "PSK31", "JS8", "DIGITAL"];

    public void Tick()
    {
        UtcClock = clock.GetUtcNow().ToString("HH:mm:ss");
        LocalClock = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), LocalZone).ToString("HH:mm:ss");
        UpdateTiming();
    }

    public async Task InitializeAsync()
    {
        Tick();
        await GuardAsync(async () =>
        {
            await RefreshRecentAsync();
            preferences = store.Read();
            if (!store.Exists && Recent.FirstOrDefault() is { } recent)
                preferences = preferences.Remember(recent);
            SelectedLanguage = Localization.SupportedLanguage(preferences.Language);
            QuickLogging = preferences.QuickLogging;
            ShowLocalTime = preferences.ShowLocalTime;
            DigitalReport = preferences.DigitalReport;
            Station.Load(preferences.Station);
            SidebarCollapsed = Desktop.SidebarCollapsed;
            OnPropertyChanged(nameof(MapToolbarExpanded));
            MapOptions = preferences.Map;
            MapTileTemplate = MapOptions.CustomTileUrl;
            MapTileCredit = MapOptions.CustomAttribution;
            Theme = GeoTheme.Normalize(preferences.Theme);
            DirectoryProvider = preferences.DirectoryProvider;
            DirectoryUsername = preferences.DirectoryUsername;
            ResetDraft(waiting: true);
        });
        await QueryAsync();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private void New()
    {
        StartDraftOn(1);
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private void NewDashboard() => StartDraftOn(0);

    private void StartDraftOn(int target)
    {
        if (!CanDiscard()) return;
        ResetDraft(waiting: false);
        StatusKey = "";
        Page = target;
        FocusCallsign?.Invoke();
    }

    [RelayCommand]
    private void CancelInline()
    {
        if (Busy || !CanDiscard()) return;
        ResetDraft(waiting: true);
        StatusKey = "";
    }

    private bool CanDiscard() => !IsDirty || ConfirmDiscard?.Invoke() == true;

    private void ResetDraft(bool waiting) => LoadDraft(preferences.CreateDraft(), waiting);

    private void LoadDraft(Qso contact, bool waiting = false)
    {
        timing = new ContactTiming(clock, contact, waiting);
        completed = false;
        sentManual = receivedManual = false;
        Draft = contact;
        OnPropertyChanged(nameof(IsEditingHistory));
        LoadLocation(contact);
        baseline = contact with { };
        StartText = Format(timing.DisplayStart);
        EndText = Format(timing.DisplayEnd);
        OnPropertyChanged(nameof(Callsign));
        FrequencyText = contact.Frequency > 0 ? contact.Frequency.ToString("G", CultureInfo.InvariantCulture) : "";
        PowerText = contact.Power?.ToString("G", CultureInfo.InvariantCulture) ?? "";
        InvalidFrequency = InvalidCallsign = InvalidMode = InvalidTimestamp = InvalidPower = false;
        OnPropertyChanged(nameof(CalculatedBand));
        OnPropertyChanged(nameof(OperatingMode));
        OnPropertyChanged(nameof(RstSent));
        OnPropertyChanged(nameof(RstReceived));
        UpdateTiming();
        NotifyCommands();
        QueueHistory(Draft.Callsign);
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Edit()
    {
        if (!CanDiscard()) return;
        LoadDraft(Selected! with { });
        StatusKey = "";
        Page = 1;
        FocusCallsign?.Invoke();
    }

    [RelayCommand]
    private void ToggleStart()
    {
        if (timing is null || !CanEditDraft) return;
        timing.ToggleStart();
        StartText = Format(timing.DisplayStart);
        UpdateTiming();
    }

    [RelayCommand]
    private void ToggleEnd()
    {
        if (timing is null || !CanEditDraft) return;
        timing.ToggleEnd();
        EndText = Format(timing.DisplayEnd);
        UpdateTiming();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private void Find()
    {
        if (Page is not (2 or 4)) Page = 0;
        if (Page == 4) FocusMapSearch?.Invoke();
        else FocusSearch?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private void Cancel()
    {
        if (PickingStation) { CancelStationPicker(); return; }
        if (FullMap) { ToggleFullMap(); return; }
        if (Page != 1 || !CanDiscard()) return;
        ResetDraft(waiting: true);
        StatusKey = "";
        Page = 0;
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ApplyPreferencesAsync()
    {
        var station = Station.Build();
        if (station is null) return;
        var provider = DirectoryProvider is "HamQTH" or "QRZ" ? DirectoryProvider : "Offline";
        var secret = ReadDirectorySecret?.Invoke() ?? "";
        var priorSecret = preferences.DirectoryProvider == provider ? preferences.ProtectedDirectorySecret : "";
        if (provider != "Offline" && (secret.Length == 0 && priorSecret.Length == 0 ||
            provider == "QRZ" && string.IsNullOrWhiteSpace(DirectoryUsername)))
        {
            StatusKey = "DirectoryCredentialsMissing";
            return;
        }
        var proposed = preferences with
        {
            Language = Localization.SupportedLanguage(SelectedLanguage), QuickLogging = QuickLogging,
            ShowLocalTime = ShowLocalTime, DigitalReport = DigitalReport.Trim(),
            Station = station, StationSetupSeen = true, Theme = GeoTheme.Normalize(Theme),
            DirectoryProvider = provider, DirectoryUsername = provider == "QRZ" ? DirectoryUsername.Trim() : ""
        };
        if (proposed.DigitalReport.Length > 12)
        {
            StatusKey = "ReportInvalid";
            return;
        }
        Busy = true;
        try
        {
            await GuardAsync(async () =>
            {
                proposed = proposed with
                {
                    ProtectedDirectorySecret = provider == "Offline" ? "" :
                        secret.Length > 0 ? DirectoryLookup.Protect(secret) : priorSecret
                };
                await PersistPreferencesAsync(proposed);
                if (proposed.Station.Location != preferences.Station.Location) StopMeasuring();
                preferences = proposed;
                ClearDirectorySecret?.Invoke();
                Station.Load(station);
                OnPropertyChanged(nameof(StationCallsign));
                OnPropertyChanged(nameof(NeedsStationLocation));
                OnPropertyChanged(nameof(MapStation));
                OnPropertyChanged(nameof(NoMapStation));
                MapConfigurationChanged?.Invoke();
                if (Draft.Id == 0 || changedLocation) RefreshLocation();
                else NotifyLocation();
                if (Draft.Id == 0 && !completed) ApplyReports();
                UpdateTiming();
                StatusKey = "PreferencesSaved";
            });
        }
        finally { Busy = false; }
    }

    private void UpdateTiming()
    {
        if (timing is null) return;
        StartLocked = timing.StartLocked;
        EndLocked = timing.EndLocked;
        var start = StartLocked ? timing.DisplayStart : Parse(StartText);
        var end = EndLocked ? timing.DisplayEnd : Parse(EndText);
        if (StartLocked) StartText = Format(start);
        if (EndLocked) EndText = Format(end);
        var duration = ContactTiming.Duration(start, end);
        DurationText = (duration is { } elapsed ? TimeSpan.FromTicks(elapsed.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond) : (TimeSpan?)null)?.ToString("c", CultureInfo.InvariantCulture) ?? "—";
        LocalContactTime = ShowLocalTime && start.HasValue
            ? $"{Format(TimeZoneInfo.ConvertTimeFromUtc(start.Value, LocalZone))}  →  {Format(end.HasValue ? TimeZoneInfo.ConvertTimeFromUtc(end.Value, LocalZone) : null)}"
            : "";
        OnPropertyChanged(nameof(StartHint));
        OnPropertyChanged(nameof(EndHint));
    }

    private static string Format(DateTime? value) =>
        value?.ToString(TimestampFormat, CultureInfo.InvariantCulture) ?? "";

    private static DateTime? Parse(string value) =>
        DateTime.TryParseExact(value, TimestampFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time) ? time : null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync() => await SaveContactAsync(exiting: false);

    public Task<bool> SaveForExitAsync() => SaveContactAsync(exiting: true);

    private async Task<bool> SaveContactAsync(bool exiting)
    {
        if (Busy || completed) return false;
        InvalidCallsign = !RadioInput.IsCallsign(Draft.Callsign);
        InvalidFrequency = QsoRules.BandFor(Draft.Frequency).Length == 0;
        InvalidMode = Draft.Mode.Trim().Length is 0 or > 24;
        if (InvalidCallsign || InvalidFrequency || InvalidMode || InvalidPower || HasInputErrors?.Invoke() == true)
        {
            StatusKey = "Fix";
            return false;
        }
        ResolveCurrentCall(Draft.Callsign);
        if (LocationError.Length > 0)
        {
            StatusKey = "Fix";
            return false;
        }
        var contact = Draft with { };
        if (contact.Id == 0)
        {
            contact.StationLatitude = preferences.Station.Latitude;
            contact.StationLongitude = preferences.Station.Longitude;
        }
        if (timing is null) return false;
        if (!timing.HasStarted) timing.Begin();
        timing.Start = Parse(StartText);
        timing.End = Parse(EndText);
        if ((!EndLocked && contact.Id == 0 && timing.End is null) ||
            (!EndLocked && EndText.Length > 0 && timing.End is null) || !timing.Apply(contact))
        {
            InvalidTimestamp = true;
            StatusKey = "TimestampInvalid";
            return false;
        }
        InvalidTimestamp = false;
        if (!QsoRules.Normalize(contact))
        {
            StatusKey = "Invalid";
            return false;
        }
        StatusKey = "Saving";
        Busy = true;
        var saved = false;
        try
        {
            await GuardAsync(async () =>
            {
                await Task.Run(async () =>
                {
                    await using var db = database.Open();
                    contact.UpdatedAt = DateTime.UtcNow;
                    if (contact.Id == 0)
                    {
                        contact.CreatedAt = contact.UpdatedAt;
                        db.Add(contact);
                    }
                    else
                    {
                        db.Update(contact);
                    }
                    await db.SaveChangesAsync();
                });
                saved = true;
                timing.Finish();
                preferences = preferences.Remember(contact);
                if (Selected?.Id == contact.Id) SelectContact(contact with { });
                LoadDraft(contact with { });
                completed = true;
                OnPropertyChanged(nameof(CanEditDraft));
                var notification = "Saved";
                if (preferences.QuickLogging && !exiting)
                    ResetDraft(waiting: true);
                try { await PersistPreferencesAsync(preferences); }
                catch (Exception error)
                {
                    Log.Error(error, "Could not persist QSO defaults");
                    notification = "SavedPreferencesError";
                }
                await RefreshRecentAsync();
                await QueryAsync();
                StatusKey = notification;
            }, "SaveFailed");
        }
        finally
        {
            Busy = false;
            if (!exiting && Page is 0 or 1 && timing is { HasStarted: false } && preferences.QuickLogging)
                FocusCallsign?.Invoke();
        }
        return saved;
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task DeleteAsync()
    {
        var contact = Selected!;
        if (Draft.Id == contact.Id && !CanDiscard()) return;
        if (ConfirmDelete?.Invoke() != true)
            return;
        Busy = true;
        try
        {
            await GuardAsync(async () =>
            {
                await Task.Run(async () =>
                {
                    await using var db = database.Open();
                    await db.Contacts.Where(q => q.Id == contact.Id).ExecuteDeleteAsync();
                });
                if (Draft.Id == contact.Id)
                    ResetDraft(waiting: true);
                if (Selected?.Id == contact.Id) ClearMapSelection();
                QueueHistory(Draft.Callsign);
                StatusKey = "Deleted";
                await RefreshRecentAsync();
                offset = 0;
                await QueryAsync();
            });
        }
        finally { Busy = false; }
    }

    private bool CanChange() => !Busy;
    private bool CanEdit() => !Busy && Selected is not null;
    private bool CanSave() => !Busy && Page is 0 or 1 && !completed;
    private bool CanPrevious() => !Busy && (Page == 2 || HasFilters) && offset > 0;
    private bool CanNext() => !Busy && (Page == 2 || HasFilters) && hasNext;

    partial void OnPageChanged(int value) => NotifyCommands();
    partial void OnBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEditDraft));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        NewCommand.NotifyCanExecuteChanged();
        NewDashboardCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ThemeChangeAllowed));
        FindCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        ApplyPreferencesCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanEditDraft));
        SaveCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    partial void OnSearchChanged(string value) => QueueQuery();
    partial void OnCountryChanged(string value) => QueueQuery();
    partial void OnBandChanged(string value) => QueueQuery();
    partial void OnModeChanged(string value) => QueueQuery();
    partial void OnFromChanged(DateTime? value) => QueueQuery();
    partial void OnToChanged(DateTime? value) => QueueQuery();

    private void QueueQuery()
    {
        offset = 0;
        _ = QueryAsync(180);
    }

    [RelayCommand(CanExecute = nameof(CanPrevious))]
    private Task PreviousAsync()
    {
        offset = Math.Max(0, offset - PageSize);
        return QueryAsync();
    }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private Task NextAsync()
    {
        offset += PageSize;
        return QueryAsync();
    }

    private Task QueryAsync(int delay = 0)
    {
        searchRequest?.Cancel();
        var request = searchRequest = new CancellationTokenSource();
        var filter = new ContactFilter(Search, Country, Band, Mode, From, To);
        var skip = offset;
        var column = sortColumn;
        var ascending = sortAscending;
        return GuardAsync(async () =>
        {
            try
            {
                await Task.Delay(delay, request.Token);
                var result = await Task.Run(async () =>
                {
                    return await contactSearch.FindAsync(filter, skip, PageSize, column, ascending, request.Token);
                }, request.Token);
                if (request.IsCancellationRequested) return;
                hasNext = skip + result.Contacts.Count < result.Count;
                Rows = result.Contacts;
                ResultCount = result.Count;
                HasFilters = !filter.IsEmpty;
                NotifyCommands();
            }
            finally
            {
                if (searchRequest == request) searchRequest = null;
                request.Dispose();
            }
        });
    }

    public void QueueHistory(string input)
    {
        historyRequest?.Cancel();
        var request = historyRequest = new CancellationTokenSource();
        var call = input.Trim().ToUpperInvariant();
        History = [];
        _ = GuardAsync(async () =>
        {
            try
            {
                if (call.Length == 0) return;
                await Task.Delay(375, request.Token);
                if (!request.IsCancellationRequested) ResolveCurrentCall(call);
                var contacts = await Task.Run(async () =>
                {
                    await using var db = database.Open();
                    return await db.Contacts.AsNoTracking().Where(q => q.Callsign == call)
                        .OrderByDescending(q => q.StartUtc).Take(25).ToListAsync(request.Token);
                }, request.Token);
                if (!request.IsCancellationRequested)
                {
                    History = contacts;
                    if (call == lastLookupCall && RadioInput.IsCallsign(call) && (Draft.Id == 0 || changedLocation))
                        await ApplyDirectoryAsync(Draft, preferences, request.Token);
                }
            }
            finally
            {
                if (historyRequest == request) historyRequest = null;
                request.Dispose();
            }
        });
    }

    private async Task RefreshRecentAsync()
    {
        var snapshot = await Task.Run(async () =>
        {
            await using var db = database.Open();
            var count = await db.Contacts.CountAsync();
            var recent = await db.Contacts.AsNoTracking().OrderByDescending(q => q.Id).Take(20).ToListAsync();
            return (count, recent);
        });
        Total = snapshot.count;
        Recent = snapshot.recent;
    }

    private async Task GuardAsync(Func<Task> operation, string failureKey = "Error")
    {
        try { await operation(); }
        catch (OperationCanceledException) { }
        catch (DbUpdateException error) when (error.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            StatusKey = "Duplicate";
        }
        catch (Exception error)
        {
            Log.Error(error, "Logbook operation failed");
            StatusKey = failureKey;
        }
    }

    private static string Text(string key) => Localization.Text(key);
}
