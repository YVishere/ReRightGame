using System;

public sealed class NPCOpening
{
    public Guid NpcId => Line.NpcId;
    public NPCOpeningKind Kind { get; }
    public NPCReply Line { get; }
    public bool IsRepeat { get; }
    public string Text => Line.Text;

    internal NPCOpening(NPCOpeningKind kind, NPCReply line, bool isRepeat)
    {
        Kind = kind;
        Line = line ?? throw new ArgumentNullException(nameof(line));
        IsRepeat = isRepeat;
    }
}
