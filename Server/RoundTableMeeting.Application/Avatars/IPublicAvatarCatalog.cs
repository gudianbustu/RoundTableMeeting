namespace RoundTableMeeting.Application.Avatars;

/// <summary>提供公开头像的查询及跨进程目录租约。</summary>
public interface IPublicAvatarCatalog
{
    /// <summary>锁定目录，防止选用头像期间文件被重命名或移除。</summary>
    /// <param name="ct">取消等待的令牌。</param>
    /// <returns>持有至数据库写入完成的目录租约。</returns>
    Task<IDisposable> AcquireAsync(CancellationToken ct);

    /// <summary>在已取得租约的目录中查找头像。</summary>
    /// <param name="id">公开头像标识。</param>
    /// <returns>头像图像地址，条目不存在时返回空值。</returns>
    string? FindImageUrl(string id);
}
