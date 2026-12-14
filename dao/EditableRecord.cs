namespace MatchArena.dao;

public enum EditableRecordType
{
    PlayerProfiles = 1,
    WaitingQueueEntries = 2,
    ActiveMatches = 3,
    ActivePlayerBans = 4,
    MatchAlerts = 5
}

public sealed class EditableRecord
{
    public string Id { get; }
    public string Summary { get; }
    public IReadOnlyList<EditableField> Fields { get; }

    public EditableRecord(
        string id,
        string summary,
        IReadOnlyList<EditableField> fields)
    {
        Id = id;
        Summary = summary;
        Fields = fields;
    }
}

public sealed class EditableField
{
    public string Name { get; }
    public string Value { get; }
    public bool CanEdit { get; }

    public EditableField(string name, string value, bool canEdit)
    {
        Name = name;
        Value = value;
        CanEdit = canEdit;
    }
}
