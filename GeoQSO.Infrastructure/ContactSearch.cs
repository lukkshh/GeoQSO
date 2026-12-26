using GeoQSO.Core;
using Microsoft.EntityFrameworkCore;

namespace GeoQSO.Infrastructure;

public sealed record ContactFilter(string Text, string Country, string Band, string Mode, DateTime? From, DateTime? To)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(Text) && string.IsNullOrWhiteSpace(Country) &&
        string.IsNullOrWhiteSpace(Band) && string.IsNullOrWhiteSpace(Mode) && From is null && To is null;
}

public sealed record ContactPage(IReadOnlyList<Qso> Contacts, int Count);

public sealed class ContactSearch(LogDatabase database)
{
    public async Task<ContactPage> FindAsync(ContactFilter filter, int offset, int limit,
        string sortColumn, bool ascending, CancellationToken token)
    {
        await using var db = database.Open();
        var query = Filter(db.Contacts.AsNoTracking(), filter);
        var count = await query.CountAsync(token);
        var ordered = sortColumn switch
        {
            nameof(Qso.StartUtc) => Order(query, q => q.StartUtc, ascending),
            nameof(Qso.Frequency) => Order(query, q => q.Frequency, ascending),
            nameof(Qso.Distance) or nameof(Qso.Power) => Order(query, q => EF.Property<double?>(q, sortColumn), ascending),
            nameof(Qso.QslSent) or nameof(Qso.QslReceived) => Order(query, q => EF.Property<bool>(q, sortColumn), ascending),
            nameof(Qso.Callsign) or nameof(Qso.OperatorName) or nameof(Qso.Country) or nameof(Qso.Band) or nameof(Qso.Mode) or
                nameof(Qso.RstSent) or nameof(Qso.RstReceived) =>
                Order(query, q => EF.Property<string>(q, sortColumn), ascending),
            _ => query.OrderByDescending(q => q.StartUtc)
        };
        var contacts = await ordered.ThenByDescending(q => q.Id).Skip(offset).Take(limit).ToListAsync(token);
        return new ContactPage(contacts, count);
    }

    public async Task<IReadOnlyList<Qso>> MappedAsync(ContactFilter filter, CancellationToken token)
    {
        await using var db = database.Open();
        return await Filter(db.Contacts.AsNoTracking(), filter)
            .Where(q => q.Latitude >= -90 && q.Latitude <= 90 && q.Longitude >= -180 && q.Longitude <= 180)
            .OrderBy(q => q.Id).ToListAsync(token);
    }

    private static IQueryable<Qso> Filter(IQueryable<Qso> query, ContactFilter filter)
    {
        var text = filter.Text.Trim();
        if (text.Length > 0)
        {
            var frequency = text.Replace(',', '.');
            query = query.Where(q => LogContext.ContainsText(q.Callsign, text) ||
                LogContext.ContainsText(q.Country, text) || LogContext.ContainsText(q.OperatorName, text) ||
                LogContext.ContainsText(q.Qth, text) || q.Frequency.ToString().Contains(frequency) ||
                LogContext.ContainsText(q.Band, text) || LogContext.ContainsText(q.Mode, text) ||
                LogContext.ContainsText(q.Grid, text) || LogContext.ContainsText(q.Comments, text));
        }
        var country = filter.Country.Trim();
        var band = filter.Band.Trim().ToUpperInvariant();
        var mode = filter.Mode.Trim().ToUpperInvariant();
        if (country.Length > 0) query = query.Where(q => LogContext.ContainsText(q.Country, country));
        if (band.Length > 0) query = query.Where(q => q.Band.ToUpper() == band);
        if (mode.Length > 0) query = query.Where(q => q.Mode.ToUpper() == mode);
        if (filter.From is { } start) query = query.Where(q => q.StartUtc >= start.Date);
        if (filter.To is { } end && end.Date < DateTime.MaxValue.Date)
        {
            var exclusive = end.Date.AddDays(1);
            query = query.Where(q => q.StartUtc < exclusive);
        }

        return query;
    }

    private static IOrderedQueryable<Qso> Order<T>(IQueryable<Qso> query,
        System.Linq.Expressions.Expression<Func<Qso, T>> key, bool ascending) =>
        ascending ? query.OrderBy(key) : query.OrderByDescending(key);
}
