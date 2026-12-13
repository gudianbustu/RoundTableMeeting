namespace RoundTableMeeting.Market;

/// <summary>从公开仓库读取并校验过的圆桌插件目录。</summary>
/// <param name="RepositoryId">GitHub 分配的仓库标识。</param>
/// <param name="Repository">仓库所有者和仓库名。</param>
/// <param name="Name">目录名称。</param>
/// <param name="Description">目录简介。</param>
/// <param name="Plugins">该仓库发布的插件。</param>
internal sealed record MarketSource(long RepositoryId, string Repository, string Name, string Description, MarketPlugin[] Plugins)
{
    internal string Fingerprint => Plugins[0].Packages[0].Fingerprint;
}
