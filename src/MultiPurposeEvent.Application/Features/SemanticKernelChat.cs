using MediatR;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Application.Features;

/// <summary>Same agent task, second engine: Semantic Kernel. Compare the two in the README.</summary>
public sealed record SkChatCommand(string Message, Guid? ConversationId, Guid? UserId) : IRequest<AgentReply>;

public sealed class SkChatHandler(IEventAssistant assistant) : IRequestHandler<SkChatCommand, AgentReply>
{
    public Task<AgentReply> Handle(SkChatCommand c, CancellationToken ct)
        => assistant.ChatAsync(c.Message, c.ConversationId, c.UserId, ct);
}
