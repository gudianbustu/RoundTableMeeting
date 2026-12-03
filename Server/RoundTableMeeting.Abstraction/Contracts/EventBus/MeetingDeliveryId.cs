using System.Security.Cryptography;
using System.Text;

namespace RoundTableMeeting.Abstraction.Contracts.EventBus;

/// <summary>生成逐身份、逐用途的投递标识。</summary>
public static class MeetingDeliveryId
{
    /// <summary>跨重投和重启生成相同的派生标识。</summary>
    /// <param name="meetingId">本场会议标识。</param>
    /// <param name="sourceId">已保存的来源标识。</param>
    /// <param name="participantId">目标参会身份。</param>
    /// <param name="type">出站事件类型。</param>
    /// <returns>由事实、目标和类型派生的标识。</returns>
    public static Guid Create(Guid meetingId, Guid sourceId, Guid participantId, string type)
    {
        var key = Encoding.UTF8.GetBytes($"roundtable.delivery.v1/{meetingId:N}/{sourceId:N}/{participantId:N}/{type}");
        var digest = SHA256.HashData(key);
        digest[6] = (byte)((digest[6] & 0x0f) | 0x80);
        digest[8] = (byte)((digest[8] & 0x3f) | 0x80);
        return new Guid(digest.AsSpan(0, 16), bigEndian: true);
    }
}
