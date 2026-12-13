using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using RoundTableMeeting.Market;
using RoundTableMeeting.RoomChat.Extension;
using RoundTableMeeting.Scene.Sdk;

namespace RoundTableMeeting.IntegrationTests;

public sealed class MarketFilesTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("roundtable-market-");
    private const string Id = "board";
    private string Extensions => Path.Combine(root.FullName, "extensions");
    private string Market => Path.Combine(root.FullName, "market");
    private string Live => Path.Combine(Extensions, Id);
    private MarketFiles Files => new(Extensions, Market);
    private static readonly MarketPlugin Plugin = new(Id, "棋盘", "", "1.0.0", ["棋类"],
        typeof(ISceneExtension).Assembly.GetName().Version!.ToString(3), "v1", []);

    public void Dispose() => root.Delete(true);

    private string Package(MarketPlugin plugin, Action<ZipArchive>? extra = null,
        string client = "client/index.js", string? assembly = null)
    {
        var path = Path.Combine(root.FullName, $"{Guid.NewGuid():N}.zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var stream = archive.CreateEntry("extension.json").Open())
            JsonSerializer.Serialize(stream, new
            {
                id = plugin.Id, name = plugin.Name, version = plugin.Version, tags = plugin.Tags,
                client = new { entry = client }, server = new { entry = "server/plugin.dll" }
            });
        using (var writer = new StreamWriter(archive.CreateEntry("client/index.js").Open()))
            writer.Write(plugin.Version);
        archive.CreateEntryFromFile(assembly ?? typeof(MeetingScene).Assembly.Location, "server/plugin.dll");
        extra?.Invoke(archive);
        return path;
    }

    [Fact]
    public void ValidationIsOfflineAndAbortedFirstInstallLeavesNoScannedDirectory()
    {
        var zip = Package(Plugin);
        Files.Validate(zip, Plugin);
        Assert.False(Directory.Exists(Extensions));
        Files.Apply(Id, zip, Plugin);
        File.WriteAllText(Path.Combine(Live, "game.db"), "初始化中");
        Files.Recover();
        Files.Recover();
        Assert.Empty(Directory.EnumerateDirectories(Extensions));
        var failed = Assert.Single(Directory.GetFiles(Market, "game.db", SearchOption.AllDirectories));
        Assert.Equal("初始化中", File.ReadAllText(failed));
    }

    [Fact]
    public void UpgradeRestoresOriginalDataAfterFailedMigrationAndCommitsAsOneVersion()
    {
        Files.Apply(Id, Package(Plugin), Plugin);
        Files.Commit(Id);
        string client = Path.Combine(Live, "client", "index.js"), db = Path.Combine(Live, "board.db");
        var attachment = Path.Combine(Live, "uploads", "client", "file.dat");
        Directory.CreateDirectory(Path.GetDirectoryName(attachment)!);
        File.WriteAllText(attachment, "附件");
        File.WriteAllText(db, "原始库");
        File.WriteAllText(db + "-wal", "日志");
        var obsolete = Path.Combine(Live, "server", "obsolete.dll");
        File.WriteAllText(obsolete, "旧依赖");

        var update = Plugin with { Version = "2.0.0" };
        var zip = Package(update);
        Files.Apply(Id, zip, update);
        Assert.Equal("2.0.0", File.ReadAllText(client));
        Assert.False(File.Exists(obsolete));
        Assert.Equal("原始库", File.ReadAllText(db));
        Assert.Equal("日志", File.ReadAllText(db + "-wal"));
        Assert.Equal("附件", File.ReadAllText(attachment));
        File.WriteAllText(db, "迁移一半");
        Files.Recover(_ => false);
        Files.Rollback(Id);
        Assert.Equal("1.0.0", File.ReadAllText(client));
        Assert.Equal("原始库", File.ReadAllText(db));
        Assert.True(File.Exists(obsolete));

        Files.Apply(Id, zip, update);
        File.WriteAllText(db, "迁移完成");
        Files.Recover(id => id == Id);
        Files.Commit(Id);
        Files.Recover();
        Assert.Equal("2.0.0", File.ReadAllText(client));
        Assert.Equal("迁移完成", File.ReadAllText(db));
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(Market, "backups"), "board.db", SearchOption.AllDirectories));
        Assert.Equal("原始库", File.ReadAllText(backup));
    }

    [Fact]
    public void UninstallCanRollBackAndReinstallPreservesTheLastCommittedData()
    {
        var zip = Package(Plugin);
        Files.Apply(Id, zip, Plugin);
        Files.Commit(Id);
        var db = Path.Combine(Live, "data.sqlite");
        File.WriteAllText(db, "第一局");
        Files.Apply(Id, null, null);
        Assert.Empty(Directory.EnumerateDirectories(Extensions));
        Files.Rollback(Id);
        Assert.Equal("第一局", File.ReadAllText(db));
        Files.Apply(Id, null, null);
        Files.Commit(Id);
        Files.Apply(Id, zip, Plugin);
        File.WriteAllText(db, "无效迁移");
        Files.Rollback(Id);
        Files.Apply(Id, zip, Plugin);
        Assert.Equal("第一局", File.ReadAllText(db));
        Files.Commit(Id);
        File.WriteAllText(db, "第二局");
        Files.Apply(Id, null, null);
        Files.Recover(_ => true);
        Files.Apply(Id, zip, Plugin);
        Files.Commit(Id);
        Assert.Equal("第二局", File.ReadAllText(db));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("client/../../outside")]
    [InlineData("server/../board.db")]
    [InlineData("client/./extra.js")]
    [InlineData("client\\extra.js")]
    [InlineData("server/aux.dll")]
    [InlineData("server/file:stream")]
    [InlineData("server/file.")]
    [InlineData("client/INDEX.js")]
    [InlineData("client/index.js")]
    [InlineData("board.db")]
    [InlineData("README.md")]
    public void RejectsUnsafePathsAndDuplicates(string entry)
    {
        var zip = Package(Plugin, archive => archive.CreateEntry(entry));
        Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin));
        Assert.False(Directory.Exists(Extensions));
    }

    [Fact]
    public void RejectsSymbolicLinksAndWindowsReparsePoints()
    {
        foreach (var attributes in new[] { unchecked((int)0xA1FF0000), (int)FileAttributes.ReparsePoint })
        {
            var zip = Package(Plugin, archive => archive.CreateEntry("client/link").ExternalAttributes = attributes);
            Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin));
        }
    }

    [Fact]
    public void RejectsInvalidIdsManifestMismatchAndIncompatibleDllsBeforeChangingLiveFiles()
    {
        var zip = Package(Plugin);
        Files.Apply(Id, zip, Plugin);
        Files.Commit(Id);
        Assert.Throws<InvalidDataException>(() => Files.Apply("../escape", null, null));
        Assert.Throws<InvalidDataException>(() => Files.Apply("different", zip, Plugin));
        Assert.Throws<InvalidDataException>(() => Files.Apply(Id, zip, Plugin with { Version = "2.0.0" }));
        Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin with { Id = "other" }));
        Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin with { SdkVersion = "9.9.9" }));
        Assert.Throws<InvalidDataException>(() => Files.Validate(Package(Plugin, client: "client/missing.js"), Plugin));
        Assert.Throws<InvalidDataException>(() => Files.Validate(Package(Plugin, assembly: typeof(object).Assembly.Location), Plugin));
        Assert.Throws<InvalidDataException>(() => Files.Validate(Package(Plugin, assembly: zip), Plugin));
        Assert.Equal("1.0.0", File.ReadAllText(Path.Combine(Live, "client", "index.js")));
    }

    [Fact]
    public void RejectsOversizeZipAndExcessEntryCount()
    {
        var zip = Package(Plugin);
        using (var file = File.OpenWrite(zip)) file.SetLength(MarketFiles.MaxPackageBytes + 1);
        Assert.Contains("256 MiB", Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin)).Message);
        zip = Package(Plugin, archive =>
        {
            for (var i = 0; i < 9998; i++) archive.CreateEntry($"server/{i}");
        });
        Assert.Contains("10000", Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin)).Message);
    }

    [Theory]
    [InlineData(1024 * 1024 * 1024 + 1)]
    [InlineData(MarketFiles.MaxManifestBytes + 1)]
    [InlineData(1024)]
    public void RejectsOversizeOrForgedUncompressedLength(int length)
    {
        var zip = Package(Plugin);
        // 首个中央目录项是清单，只修改其声明长度，避免实际写出大文件。
        var bytes = File.ReadAllBytes(zip);
        int central = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(central + 24), length);
        File.WriteAllBytes(zip, bytes);
        Assert.Throws<InvalidDataException>(() => Files.Validate(zip, Plugin));
    }
}
