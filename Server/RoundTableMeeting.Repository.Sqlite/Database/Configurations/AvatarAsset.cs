using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>头像资源。</summary>
internal sealed class AvatarAsset
{
    /// <summary>标识。</summary>
    public string Id { get; set; } = "";
    /// <summary>名称。</summary>
    public string Name { get; set; } = "";
    /// <summary>所有者标识。</summary>
    public Guid? OwnerId { get; set; }
    /// <summary>PNG 图片字节。</summary>
    public byte[] Png { get; set; } = [];
}
