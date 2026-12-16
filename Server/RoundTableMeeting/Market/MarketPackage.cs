namespace RoundTableMeeting.Market;

/// <summary>来源由 GitHub 仓库数值 ID 确定，摘要绑定经批准的附件。</summary>
/// <param name="Platform">目标平台。</param>
/// <param name="Asset">发行附件名。</param>
/// <param name="Sha256">安装包摘要。</param>
internal sealed record MarketPackage(string Platform, string Asset, string Sha256)
{
    internal void Verify(MarketPlugin plugin)
    {
        if (!MarketManifest.IsId(plugin.Id) || !MarketManifest.IsRelease(plugin.Release) ||
            !MarketManifest.IsAsset(Asset) || string.IsNullOrWhiteSpace(Platform) ||
            Sha256 is not { Length: 64 } || !Sha256.All(char.IsAsciiHexDigit) ||
            plugin.Packages.Count(p => p.Platform == Platform) != 1 || !plugin.Packages.Contains(this))
            throw new InvalidDataException("安装包标识、平台、标签或摘要不正确。");
    }
}
