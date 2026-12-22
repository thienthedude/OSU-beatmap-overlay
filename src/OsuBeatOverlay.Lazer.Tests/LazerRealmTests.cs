using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;
using OsuBeatOverlay.Core.Services;
using OsuBeatOverlay.Lazer.Core.Services;
using Realms;
using Xunit;

namespace OsuBeatOverlay.Lazer.Tests;

// Test Realm models matching osu!lazer's real client.realm table & column names
[MapTo("RealmUser")]
public partial class TestRealmUser : EmbeddedObject
{
    public int OnlineID { get; set; }
    public string Username { get; set; } = string.Empty;
}

[MapTo("Ruleset")]
public partial class TestRuleset : RealmObject
{
    [PrimaryKey]
    public string ShortName { get; set; } = string.Empty;
    public int OnlineID { get; set; }
    public string Name { get; set; } = string.Empty;
}

[MapTo("BeatmapMetadata")]
public partial class TestBeatmapMetadata : RealmObject
{
    public string Title { get; set; } = string.Empty;
    public string TitleUnicode { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string ArtistUnicode { get; set; } = string.Empty;
    public TestRealmUser? Author { get; set; }
}

[MapTo("BeatmapSet")]
public partial class TestBeatmapSet : RealmObject
{
    [PrimaryKey]
    public Guid ID { get; set; } = Guid.NewGuid();
    public int OnlineID { get; set; } = -1;
    public bool DeletePending { get; set; }
    public IList<TestBeatmap> Beatmaps { get; } = null!;
}

[MapTo("Beatmap")]
public partial class TestBeatmap : RealmObject
{
    [PrimaryKey]
    public Guid ID { get; set; } = Guid.NewGuid();
    public int OnlineID { get; set; } = -1;
    public string MD5Hash { get; set; } = string.Empty;
    public string DifficultyName { get; set; } = string.Empty;
    public double StarRating { get; set; }
    public TestBeatmapSet? BeatmapSet { get; set; }
    public TestBeatmapMetadata? Metadata { get; set; }
}

[MapTo("Score")]
public partial class TestScore : RealmObject
{
    [PrimaryKey]
    public Guid ID { get; set; } = Guid.NewGuid();
    public long TotalScore { get; set; }
    public long LegacyTotalScore { get; set; }
    public double Accuracy { get; set; }
    public int MaxCombo { get; set; }
    public int Rank { get; set; }
    public DateTimeOffset Date { get; set; }
    public bool DeletePending { get; set; }
    public string BeatmapHash { get; set; } = string.Empty;
    public string StatisticsJson { get; set; } = string.Empty;
    public string ModsJson { get; set; } = string.Empty;
    public TestRealmUser? User { get; set; }
    public TestRuleset? Ruleset { get; set; }
    public TestBeatmap? BeatmapInfo { get; set; }
}

public sealed class LazerRealmTests
{
    [Fact]
    public void LazerRealmLibraryService_ReadsRealClientRealmSnapshotOwnedMapsAndScores()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuLazerRealmTest_" + Guid.NewGuid().ToString("N"));
        var dataDir = Path.Combine(tempRoot, "osu");
        var cacheDir = Path.Combine(tempRoot, "cache");
        Directory.CreateDirectory(dataDir);

        var realmPath = Path.Combine(dataDir, "client.realm");
        File.WriteAllText(Path.Combine(dataDir, "game.ini"), "Username = thienthedude\nAudioVolume = 0.8\n");
        File.WriteAllText(Path.Combine(dataDir, "framework.ini"), "WindowMode = Fullscreen\n");

        try
        {
            // Seed a real Realm binary database mirroring osu!lazer's client.realm schema.
            // Detach from xUnit's MaxConcurrencySyncContext so Realm does not post native scheduler
            // callbacks to a cross-thread sync context after disposal.
            var writeCfg = new RealmConfiguration(realmPath)
            {
                Schema = new[] { typeof(TestRealmUser), typeof(TestRuleset), typeof(TestBeatmapMetadata), typeof(TestBeatmapSet), typeof(TestBeatmap), typeof(TestScore) },
            };
            var prevSync = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                using var realm = Realm.GetInstance(writeCfg);
                realm.Write(() =>
                {
                    var maniaRuleset = realm.Add(new TestRuleset { ShortName = "mania", OnlineID = 3, Name = "osu!mania" });

                    var set1 = realm.Add(new TestBeatmapSet { OnlineID = 527220, DeletePending = false });
                    var meta1 = realm.Add(new TestBeatmapMetadata
                    {
                        Title = "JOMANDA",
                        Artist = "DJ YOSHITAKA",
                        Author = new TestRealmUser { OnlineID = 10, Username = "TakJun" },
                    });
                    var bm1 = realm.Add(new TestBeatmap
                    {
                        OnlineID = 1118574,
                        MD5Hash = "md5jomanda123",
                        DifficultyName = "7K MX",
                        StarRating = 5.42,
                        BeatmapSet = set1,
                        Metadata = meta1,
                    });
                    set1.Beatmaps.Add(bm1);

                    // Second active beatmapset
                    realm.Add(new TestBeatmapSet { OnlineID = 1703216, DeletePending = false });

                    // Soft-deleted & unsubmitted sets must NOT be counted as owned
                    realm.Add(new TestBeatmapSet { OnlineID = 999999, DeletePending = true });
                    realm.Add(new TestBeatmapSet { OnlineID = -1, DeletePending = false });

                    // Two local scores on bm1 + one soft-deleted score
                    realm.Add(new TestScore
                    {
                        TotalScore = 945210,
                        Accuracy = 0.9785,
                        MaxCombo = 842,
                        Rank = 4, // S
                        Date = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero),
                        BeatmapHash = "md5jomanda123",
                        StatisticsJson = """{"perfect":610,"great":210,"good":18,"ok":4,"meh":1,"miss":2}""",
                        ModsJson = """[{"acronym":"DT"},{"acronym":"HD"}]""",
                        User = new TestRealmUser { OnlineID = 24040193, Username = "thienthedude" },
                        Ruleset = maniaRuleset,
                        BeatmapInfo = bm1,
                    });
                    realm.Add(new TestScore
                    {
                        TotalScore = 880100,
                        Accuracy = 0.9510,
                        MaxCombo = 610,
                        Rank = 3, // A
                        Date = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero),
                        BeatmapHash = "md5jomanda123",
                        StatisticsJson = """{"perfect":500,"great":250,"good":40,"ok":12,"meh":3,"miss":8}""",
                        ModsJson = "[]",
                        User = new TestRealmUser { OnlineID = 24040193, Username = "thienthedude" },
                        Ruleset = maniaRuleset,
                        BeatmapInfo = bm1,
                    });
                    realm.Add(new TestScore
                    {
                        TotalScore = 999999,
                        Accuracy = 1.0,
                        Rank = 6,
                        DeletePending = true,
                        Date = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero),
                        BeatmapInfo = bm1,
                    });
                });
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(prevSync);
            }

            using var library = new LazerRealmLibraryService(snapshotCacheDirOverride: cacheDir);
            library.Configure(dataDir);

            Assert.True(library.IsLazerEdition);
            Assert.Equal(2, library.OwnedCount);
            Assert.True(library.IsOwned(527220));
            Assert.True(library.IsOwned(1703216));
            Assert.False(library.IsOwned(999999));
            Assert.Equal("thienthedude", library.DetectOsuUsername());
            Assert.True(library.DetectOsuFullscreenFromCfg());

            var recent = library.ReadRecentLocalScores(10);
            Assert.Equal(2, recent.Count);
            Assert.Equal(945210, recent[0].Score);
            Assert.Equal("JOMANDA", recent[0].Title);
            Assert.Equal("DJ YOSHITAKA", recent[0].Artist);
            Assert.Equal("7K MX", recent[0].Version);
            Assert.Equal("TakJun", recent[0].Creator);
            Assert.Equal("S", recent[0].Rank);
            Assert.Equal(97.85, recent[0].Accuracy);
            Assert.Equal(3, recent[0].ModeInt);
            Assert.Equal(["DT", "HD"], recent[0].Mods);
            Assert.Equal(610, recent[0].CountGeki);
            Assert.Equal(2, recent[0].CountMiss);

            var best = library.FindBestLocalScoreForBeatmap(1118574, null, 3, "thienthedude");
            Assert.NotNull(best);
            Assert.Equal(945210, best!.Score);
            Assert.Equal("S", best.Rank);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task OsuImportService_LazerEdition_DefersDuringGameplayAndFlushesViaIpc()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuLazerImportTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var fakeLazerExe = Path.Combine(tempRoot, "osu!.exe");
        var fakeOsz = Path.Combine(tempRoot, "527220 DJ YOSHITAKA - JOMANDA.osz");
        File.WriteAllText(fakeLazerExe, "stub");
        File.WriteAllText(fakeOsz, "PK\x03\x04stub");

        try
        {
            var settings = new SettingsService(Path.Combine(tempRoot, "settings.json"));
            using var library = new LazerRealmLibraryService(Path.Combine(tempRoot, "cache"));
            library.Configure(tempRoot, fakeLazerExe);

            var launcher = new FakeLauncher();
            var importer = new OsuImportService(settings, library, launcher, appDataFolderName: "OsuBeatOverlay-Lazer-Test");

            // Simulate osu!lazer running (title bar doesn't say playing map, so telemetry reports GameState == 2!)
            importer.UpdateOsuWindowState(new OsuWindowState(true, true, false, false, null, fakeLazerExe, 0, 0, 1920, 1080));
            importer.UpdateTelemetryGameplayState(true);

            string? callbackStatus = null;
            var res = await importer.ImportDownloadedOszAsync("t1", 527220, fakeOsz, (_, status, _) => callbackStatus = status);
            Assert.Equal(DownloadStatuses.WaitingForGameplayEnd, res.FinalStatus);
            Assert.Empty(launcher.Launched);
            Assert.Equal(1, importer.PendingImportCount);

            // Gameplay finishes -> telemetry notifies false -> Lazer IPC flush launches osu!.exe "<osz>"!
            importer.UpdateTelemetryGameplayState(false);
            await Task.Delay(500);

            Assert.Single(launcher.Launched);
            Assert.Equal(DownloadStatuses.Completed, callbackStatus);
            Assert.True(library.IsOwned(527220));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private sealed class FakeLauncher : IOsuImportLauncher
    {
        public List<string> Launched { get; } = [];
        public void LaunchOszWithOsu(string osuExePath, string oszFilePath) => Launched.Add(oszFilePath);
    }
}
