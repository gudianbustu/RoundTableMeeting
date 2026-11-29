using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace RoundTableMeeting.Repository.Sqlite.Database.Configurations;

/// <summary>头像选择记录。</summary>
internal sealed class AvatarSelection
{
    /// <summary>所有者标识。</summary>
    public Guid OwnerId { get; set; }
    /// <summary>是否为账号。</summary>
    public bool IsAccount { get; set; }
    /// <summary>地址。</summary>
    public string Url { get; set; } = "";
}
