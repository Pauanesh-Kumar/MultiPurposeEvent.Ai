namespace MultiPurposeEvent.Infrastructure.Persistence;

public sealed class ConversationRow
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public Guid Version { get; set; }
    public string MessagesJson { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}
