namespace RoundTableMeeting.Domain.Repositories;

/// <summary>头像条目。</summary>
/// <param name="Id">标识。</param>
/// <param name="Name">名称。</param>
/// <param name="ImageUrl">图片地址。</param>
/// <param name="Category">分类。</param>
public sealed record AvatarEntry(string Id, string Name, string ImageUrl, string Category);
