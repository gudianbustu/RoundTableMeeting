using System.Security.Cryptography;
namespace RoundTableMeeting.Domain.Entities;

public sealed partial class AgentConnectionSession
{
    // Versioned adapter tag persisted in the existing transport column. Lease storage remains compatible.
    /// <summary>使用参会者可见序号的传输协议标识。</summary>
    public const string ParticipantSequenceTransport = "mcp-streamable-http-participant-v2";
    /// <summary>为按参会者可见序号读取消息的协议创建连接。</summary>
    /// <param name="meetingId">会议标识。</param>
    /// <param name="participantId">参会者标识。</param>
    /// <param name="binding">用于核对连接归属的传输绑定。</param>
    /// <param name="generation">代次。</param>
    /// <param name="now">本次操作使用的时间。</param>
    /// <returns>Agent 在会议中的连接会话。</returns>
    public static AgentConnectionSession CreateParticipantSequence(Guid meetingId, Guid participantId, string binding, long generation, DateTimeOffset now)
    {
        var connection = CreateActivating(meetingId, participantId, 100000, binding, generation,
            Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), now);
        connection.Transport = ParticipantSequenceTransport;
        return connection;
    }
}
