using RoundTableMeeting.Abstraction.Contracts.RealtimeChat;
namespace RoundTableMeeting.AgentCollaboration;

/// <summary>MCP消息分片。</summary>
/// <param name="Message">消息。</param>
/// <param name="ContentOffset">正文偏移量。</param>
/// <param name="TotalContentCharacters">正文总字符数。</param>
/// <param name="Complete">是否已处理完全部内容。</param>
public sealed record McpMessageFragment(MessageDto Message, int ContentOffset, int TotalContentCharacters, bool Complete)
{
    /// <summary>讨论话题标识。</summary>
    public Guid? DiscussionTopicId { get; init; }
}
