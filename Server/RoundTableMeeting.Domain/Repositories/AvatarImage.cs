namespace RoundTableMeeting.Domain.Repositories;

public sealed record AvatarImage(byte[] Bytes, Guid? OwnerId);
