internal sealed class NPCPendingOpening
{
    public NPCOpeningKind Kind { get; }
    public string StageDirection { get; }
    public NPCReply Line { get; }

    public NPCPendingOpening(NPCOpeningKind kind, string stageDirection, NPCReply line)
    {
        Kind = kind;
        StageDirection = stageDirection;
        Line = line;
    }
}
