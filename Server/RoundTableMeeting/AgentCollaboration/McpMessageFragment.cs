using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

public sealed record McpMessageFragment(MessageDto Message, int ContentOffset, int TotalContentCharacters, bool Complete)
{
    public Guid? DiscussionTopicId { get; init; }
}
