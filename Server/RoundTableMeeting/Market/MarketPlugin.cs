namespace RoundTableMeeting.Market;

/// <summary>市场中一个插件的发布信息。</summary>
/// <param name="Id">场景扩展标识。</param>
/// <param name="Name">展示名称。</param>
/// <param name="Description">插件简介。</param>
/// <param name="Version">插件版本。</param>
/// <param name="Tags">用于分类的标签。</param>
/// <param name="SdkVersion">构建所用的场景开发包版本。</param>
/// <param name="Release">当前仓库的发布标签。</param>
/// <param name="Packages">各目标平台的安装包。</param>
internal sealed record MarketPlugin(string Id, string Name, string Description, string Version, string[] Tags,
    string SdkVersion, string Release, MarketPackage[] Packages);
