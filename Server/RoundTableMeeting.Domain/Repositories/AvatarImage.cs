namespace RoundTableMeeting.Domain.Repositories;

/// <summary>头像图片。</summary>
/// <param name="Bytes">字节数。</param>
/// <param name="OwnerId">所有者标识。</param>
public sealed record AvatarImage(byte[] Bytes, Guid? OwnerId);
