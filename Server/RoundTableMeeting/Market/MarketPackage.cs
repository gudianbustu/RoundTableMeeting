using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace RoundTableMeeting.Market;

/// <summary>发布标签下的插件安装包。</summary>
/// <param name="Platform">目标运行平台。</param>
/// <param name="Asset">发布附件的文件名。</param>
/// <param name="Sha256">安装包的十六进制摘要。</param>
/// <param name="PublicKey">发布者的 P-256 公钥，使用 Base64 编码的 DER SPKI。</param>
/// <param name="Signature">发布者对插件及附件元数据的签名，使用 Base64 编码的 IEEE P1363 格式。</param>
internal sealed record MarketPackage(string Platform, string Asset, string Sha256, string PublicKey, string Signature)
{
    internal string Fingerprint => Convert.ToHexStringLower(SHA256.HashData(Decode(PublicKey, 91)));

    internal static MarketPackage Sign(MarketPlugin plugin, string platform, string asset, string sha256, ECDsa key)
    {
        if (key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            throw new InvalidDataException("发布签名必须使用 ECDSA P-256 密钥。");
        var package = new MarketPackage(platform, asset, sha256.ToLowerInvariant(),
            Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), "");
        var signature = key.SignHash(package.PayloadHash(plugin), DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return package with { Signature = Convert.ToBase64String(signature) };
    }

    internal void Verify(MarketPlugin plugin)
    {
        var publicKey = Decode(PublicKey, 91);
        var signature = Decode(Signature, 64);
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(publicKey, out var read);
            if (read == publicKey.Length && key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value &&
                key.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(publicKey) &&
                key.VerifyHash(PayloadHash(plugin), signature, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return;
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("插件发布公钥或签名无效。", ex);
        }
        throw new InvalidDataException($"插件 {plugin.Id} 的发布签名校验失败。");
    }

    private static byte[] Decode(string encoded, int length)
    {
        var bytes = new byte[length];
        if (string.IsNullOrEmpty(encoded) || !Convert.TryFromBase64String(encoded, bytes, out var written) ||
            written != length || Convert.ToBase64String(bytes) != encoded)
            throw new InvalidDataException("必须提供有效的 P-256 发布公钥和签名。");
        return bytes;
    }

    private byte[] PayloadHash(MarketPlugin plugin)
    {
        // 每个字段先写 4 字节大端长度，再写 UTF-8 字节。标签列表另写 4 字节大端元素个数。
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Number(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            hash.AppendData(bytes);
        }
        void Field(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            Number(bytes.Length);
            hash.AppendData(bytes);
        }
        Field("RoundTableMeeting.market.package.v1");
        Field(plugin.Id);
        Field(plugin.Name);
        Field(plugin.Description);
        Field(plugin.Version);
        Field(plugin.SdkVersion);
        Field(plugin.Release);
        Number(plugin.Tags.Length);
        foreach (var tag in plugin.Tags) Field(tag);
        Field(Platform);
        Field(Asset);
        Field(Sha256.ToLowerInvariant());
        Field(PublicKey);
        return hash.GetHashAndReset();
    }
}
