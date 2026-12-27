namespace GeoQSO.Core;

public sealed class QsoSelection
{
    public Qso? Contact { get; private set; }
    public int MapEpoch { get; private set; }

    public bool Select(Qso? contact)
    {
        if (contact == Contact) return false;
        Contact = contact;
        MapEpoch++;
        return true;
    }

    public bool ToggleRow(Qso contact) => Select(Contact?.Id == contact.Id ? null : contact);

    // Map requests remain ordered with each other. A desktop selection invalidates requests
    // from the map's previous view of that selection.
    public bool SelectFromMap(Qso? contact, int epoch)
    {
        if (epoch != MapEpoch || contact == Contact) return false;
        Contact = contact;
        if (contact is null) MapEpoch++;
        return true;
    }
}
