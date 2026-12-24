using System.Net;
using System.Text;
using System.Text.Json;
using OsuBeatOverlay.Core.Models;
using OsuBeatOverlay.Core.Native;
using OsuBeatOverlay.Core.Services;
using Xunit;

namespace OsuBeatOverlay.Tests;

public sealed class CoreServiceTests
{
    [Theory]
    [InlineData("https://osu.ppy.sh/beatmapsets/39804#osu/129891", 39804L, 129891L)]
    [InlineData("https://osu.ppy.sh/beatmapsets/2595865", 2595865L, null)]
    [InlineData("https://osu.ppy.sh/s/39804", 39804L, null)]
    [InlineData("https://old.ppy.sh/s/1011011", 1011011L, null)]
    [InlineData("osu://dl/39804", 39804L, null)]
    [InlineData("https://osu.ppy.sh/b/129891", null, 129891L)]
    [InlineData("https://osu.ppy.sh/beatmaps/129891", null, 129891L)]
    public void BeatmapUrlParser_ParsesValidClipboardUrls(string input, long? expectedSetId, long? expectedBmId)
    {
        var ok = BeatmapUrlParser.TryParseClipboardUrl(input, out var parsed);
        Assert.True(ok);
        Assert.NotNull(parsed);
        Assert.Equal(expectedSetId, parsed!.BeatmapsetId);
        Assert.Equal(expectedBmId, parsed.BeatmapId);
    }

    [Theory]
    [InlineData("39804")]
    [InlineData("https://example.com/beatmapsets/39804")]
    [InlineData("freedom dive")]
    public void BeatmapUrlParser_RejectsNonOsuUrlsForClipboard(string input)
    {
        Assert.False(BeatmapUrlParser.TryParseClipboardUrl(input, out _));
    }

    [Theory]
    [InlineData("39804", 39804L, null)]
    [InlineData("s/39804", 39804L, null)]
    [InlineData("#39804", 39804L, null)]
    [InlineData("b/129891", null, 129891L)]
    public void BeatmapUrlParser_ParsesSearchShorthands(string input, long? expectedSetId, long? expectedBmId)
    {
        var ok = BeatmapUrlParser.TryParseSearchReference(input, out var parsed);
        Assert.True(ok);
        Assert.NotNull(parsed);
        Assert.Equal(expectedSetId, parsed!.BeatmapsetId);
        Assert.Equal(expectedBmId, parsed.BeatmapId);
    }

    [Theory]
    [InlineData("osu!", false, null)]
    [InlineData("osu!cuttingedge", false, null)]
    [InlineData("osu!  - xi - FREEDOM DiVE [FOUR DIMENSIONS]", true, "xi - FREEDOM DiVE [FOUR DIMENSIONS]")]
    [InlineData("osu! - Camellia - GHOST [EX]", true, "Camellia - GHOST [EX]")]
    public void OsuTitleParser_DetectsGameplayState(string title, bool expectedPlaying, string? expectedMap)
    {
        var playing = OsuTitleParser.TryParsePlayingMap(title, out var mapTitle);
        Assert.Equal(expectedPlaying, playing);
        Assert.Equal(expectedMap, mapTitle);
    }

    [Theory]
    [InlineData("Alt+D", true, "Alt+D")]
    [InlineData("ctrl + shift + o", true, "Ctrl+Shift+O")]
    [InlineData("F9", true, "F9")]
    [InlineData("D", false, null)]
    [InlineData("", false, null)]
    public void HotkeyParser_ValidatesAndNormalizes(string raw, bool expectedOk, string? expectedNormalized)
    {
        var ok = HotkeyParser.TryParse(raw, out var parsed);
        Assert.Equal(expectedOk, ok);
        if (expectedOk)
        {
            Assert.NotNull(parsed);
            Assert.Equal(expectedNormalized, parsed!.NormalizedText);
        }
    }

    [Fact]
    public void MirrorApiService_ParsesOsuV2JsonAndAppliesAdvancedFilters()
    {
        const string sampleJson = """
        [
          {
            "id": 39804,
            "title": "FREEDOM DiVE",
            "artist": "xi",
            "creator": "Nakagawa-Kanon",
            "status": "ranked",
            "ranked": 1,
            "bpm": 222.22,
            "nsfw": false,
            "genre_id": 2,
            "language_id": 5,
            "play_count": 5000000,
            "favourite_count": 25000,
            "beatmaps": [
              {
                "id": 129891,
                "version": "FOUR DIMENSIONS",
                "mode": "osu",
                "mode_int": 0,
                "difficulty_rating": 7.57,
                "total_length": 267,
                "ar": 9.0,
                "cs": 4.0,
                "accuracy": 8.0,
                "drain": 6.0,
                "bpm": 222.22
              }
            ]
          }
        ]
        """;

        using var doc = JsonDocument.Parse(sampleJson);
        var items = MirrorApiService.ParseOsuV2BeatmapsetArray(doc.RootElement);
        Assert.Single(items);

        var set = items[0];
        Assert.Equal(39804, set.Id);
        Assert.Equal(8.0, set.Beatmaps[0].Od);
        Assert.Equal(6.0, set.Beatmaps[0].Hp);

        var matchingQuery = new BeatmapSearchQuery
        {
            Mode = 0,
            Status = "leaderboard",
            MinStars = 7.0,
            MaxStars = 8.0,
            MinBpm = 200,
            MinAr = 8.5,
            MaxAr = 9.5,
            GenreId = 2,
            LanguageId = 5,
            HideOwned = true,
        };
        Assert.True(MirrorApiService.MatchesLocalFilters(set, matchingQuery, _ => false));
        Assert.False(MirrorApiService.MatchesLocalFilters(set, matchingQuery, id => id == 39804));

        var tooFastQuery = new BeatmapSearchQuery { MinBpm = 250 };
        Assert.False(MirrorApiService.MatchesLocalFilters(set, tooFastQuery, _ => false));
    }

    [Fact]
    public void MirrorApiService_OrdersDownloadCandidatesByPreference()
    {
        var list = MirrorApiService.GetDownloadCandidates(39804, noVideo: true, preferredMirror: "sayobot");
        Assert.Equal("sayobot", list[0].MirrorId);
        Assert.Contains("novideo/39804", list[0].Url);
        Assert.Equal(5, list.Count);
        Assert.Contains(list, c => c.MirrorId == "osudirect" && c.Url.EndsWith("/39804n"));
    }

    [Fact]
    public void LocalLibraryService_ScansSongsFolderAndCustomBeatmapDirectory()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuOverlayTest_" + Guid.NewGuid().ToString("N"));
        var customSongs = Path.Combine(tempRoot, "CustomSongs");
        Directory.CreateDirectory(tempRoot);
        Directory.CreateDirectory(customSongs);
        Directory.CreateDirectory(Path.Combine(customSongs, "39804 xi - FREEDOM DiVE"));
        File.WriteAllText(Path.Combine(customSongs, "1011011 Sample.osz"), "stub");
        File.WriteAllText(Path.Combine(tempRoot, "osu!.exe"), "stub");
        File.WriteAllText(Path.Combine(tempRoot, "osu!.TestPlayer.cfg"), $"BeatmapDirectory = {customSongs}\n");

        try
        {
            using var lib = new LocalLibraryService();
            lib.Configure(tempRoot);
            Assert.Equal(customSongs, lib.ResolvedSongsDirectory);
            Assert.True(lib.IsOwned(39804));
            Assert.True(lib.IsOwned(1011011));
            Assert.False(lib.IsOwned(999999));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task OsuImportService_DefersImportWhilePlayingAndFlushesAfterMapEnds()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuOverlayImport_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var fakeExe = Path.Combine(tempRoot, "osu!.exe");
        var fakeOsz = Path.Combine(tempRoot, "39804 test.osz");
        var settingsPath = Path.Combine(tempRoot, "settings.json");
        File.WriteAllText(fakeExe, "exe");
        File.WriteAllText(fakeOsz, "zip");

        try
        {
            var settings = new SettingsService(settingsPath);
            using var lib = new LocalLibraryService();
            lib.Configure(tempRoot);
            var launcher = new FakeLauncher();
            var importer = new OsuImportService(settings, lib, launcher);

            // Simulate osu! currently playing a map
            importer.UpdateOsuWindowState(new OsuWindowState(
                IsRunning: true, IsForeground: true, IsMinimized: false,
                IsPlayingMap: true, CurrentPlayingTitle: "Song [Hard]",
                OsuExecutablePath: fakeExe, 0, 0, 1920, 1080));

            var callbackStatuses = new List<string>();
            var result = await importer.ImportDownloadedOszAsync(
                "task1", 39804, fakeOsz, (_, st, _) => callbackStatuses.Add(st));

            Assert.Equal(DownloadStatuses.WaitingForGameplayEnd, result.FinalStatus);
            Assert.Empty(launcher.Launched);
            Assert.Equal(1, importer.PendingImportCount);

            // Simulate map ending -> returned to Song Select
            importer.UpdateOsuWindowState(new OsuWindowState(
                IsRunning: true, IsForeground: true, IsMinimized: false,
                IsPlayingMap: false, CurrentPlayingTitle: null,
                OsuExecutablePath: fakeExe, 0, 0, 1920, 1080));

            await Task.Delay(500);
            Assert.Single(launcher.Launched);
            Assert.Equal(fakeOsz, launcher.Launched[0]);
            Assert.Contains(DownloadStatuses.Completed, callbackStatuses);
            Assert.True(lib.IsOwned(39804));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadManagerService_RejectsHtmlAndFallsBackToWorkingMirror()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuOverlayDl_" + Guid.NewGuid().ToString("N"));
        var songsDir = Path.Combine(tempRoot, "Songs");
        var cacheDir = Path.Combine(tempRoot, "Cache");
        Directory.CreateDirectory(songsDir);
        Directory.CreateDirectory(cacheDir);
        File.WriteAllText(Path.Combine(tempRoot, "osu!.exe"), "exe");

        try
        {
            var settings = new SettingsService(Path.Combine(tempRoot, "settings.json"));
            using var lib = new LocalLibraryService();
            lib.Configure(tempRoot);
            var importer = new OsuImportService(settings, lib, new FakeLauncher());

            var validZipBytes = new byte[512];
            validZipBytes[0] = 0x50; // P
            validZipBytes[1] = 0x4B; // K
            validZipBytes[2] = 0x03;
            validZipBytes[3] = 0x04;

            var handler = new FakeMirrorHttpHandler(req =>
            {
                if (req.RequestUri!.Host.Contains("osu.direct"))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("<html>Rate limited</html>", Encoding.UTF8, "text/html"),
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(validZipBytes),
                };
            });

            using var http = new HttpClient(handler);
            using var dm = new DownloadManagerService(settings, importer, http, cacheDir);

            var doneTcs = new TaskCompletionSource<DownloadTaskItem>();
            dm.QueueChanged += list =>
            {
                var t = list.FirstOrDefault(x => x.BeatmapsetId == 39804);
                if (t is not null && t.Status is DownloadStatuses.Completed or DownloadStatuses.Failed)
                    doneTcs.TrySetResult(t);
            };

            dm.Enqueue(new DownloadRequest { BeatmapsetId = 39804, Artist = "xi", Title = "FREEDOM DiVE" });

            var finished = await doneTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(DownloadStatuses.Completed, finished.Status);
            Assert.Equal("Sayobot", finished.ActiveMirror);
            Assert.True(lib.IsOwned(39804));
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void LocalLibraryService_DetectsOsuUsernameFromCfg()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuOverlayUserCfg_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        File.WriteAllText(Path.Combine(tempRoot, "osu!.exe"), "stub");
        File.WriteAllText(Path.Combine(tempRoot, "osu!.ASaa.cfg"), "BeatmapDirectory = Songs\nUsername = MyOsuPlayer7K\n");

        try
        {
            using var lib = new LocalLibraryService();
            lib.Configure(tempRoot);
            Assert.Equal("MyOsuPlayer7K", lib.DetectOsuUsername());
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void OsuProfileService_ParsesProfileHtmlAndScoresJson()
    {
        var payload = """
        {
          "current_mode": "mania",
          "user": {
            "id": 7562902,
            "username": "TestMania",
            "avatar_url": "https://a.ppy.sh/7562902",
            "cover_url": "https://assets.ppy.sh/cover.jpg",
            "country_code": "VN",
            "country": { "name": "Vietnam" },
            "playmode": "mania",
            "is_supporter": true,
            "rank_highest": { "rank": 420 },
            "statistics": {
              "global_rank": 512,
              "country_rank": 12,
              "pp": 9876.5,
              "hit_accuracy": 97.42,
              "play_count": 15420,
              "play_time": 360000,
              "level": { "current": 98, "progress": 64 },
              "grade_counts": { "ssh": 10, "ss": 25, "sh": 40, "s": 120, "a": 300 }
            },
            "rank_history": { "data": [600, 580, 540, 512] }
          }
        }
        """;
        var encoded = WebUtility.HtmlEncode(payload);
        var html = $"<html><body><div class=\"js-react--profile-page\" data-initial-data=\"{encoded}\"></div></body></html>";

        var profile = OsuProfileService.ParseProfilePageHtml(html, "mania");
        Assert.NotNull(profile);
        Assert.Equal(7562902, profile!.Id);
        Assert.Equal("TestMania", profile.Username);
        Assert.Equal("mania", profile.Mode);
        Assert.Equal("VN", profile.CountryCode);
        Assert.Equal(512, profile.GlobalRank);
        Assert.Equal(12, profile.CountryRank);
        Assert.Equal(420, profile.HighestRank);
        Assert.Equal(9876.5, profile.Pp);
        Assert.Equal(4, profile.RankHistory.Count);
        Assert.Equal(120, profile.GradeCounts.S);

        const string scoresJson = """
        [
          {
            "id": 9991,
            "beatmap_id": 5798751,
            "rank": "S",
            "passed": true,
            "pp": 412.6,
            "accuracy": 0.9744,
            "legacy_total_score": 965432,
            "max_combo": 1120,
            "mods": [{ "acronym": "DT" }, { "acronym": "CL" }],
            "statistics": { "perfect": 500, "great": 300, "good": 20, "ok": 5, "meh": 1, "miss": 0 },
            "ended_at": "2026-12-20T16:10:00Z",
            "beatmap": { "id": 5798751, "beatmapset_id": 2595865, "version": "Insane", "mode": "mania", "mode_int": 3, "difficulty_rating": 6.45, "total_length": 180, "bpm": 180 },
            "beatmapset": { "id": 2595865, "title": "FOXGLOVE", "artist": "Xyris", "creator": "Critical_Star" }
          }
        ]
        """;

        using var doc = JsonDocument.Parse(scoresJson);
        var scores = OsuProfileService.ParseScoresJson(doc.RootElement, id => id == 2595865);
        Assert.Single(scores);
        Assert.Equal("FOXGLOVE", scores[0].Title);
        Assert.Equal(97.44, scores[0].Accuracy);
        Assert.Equal(412.6, scores[0].Pp);
        Assert.Single(scores[0].Mods);
        Assert.Equal("DT", scores[0].Mods[0]);
        Assert.Equal(500, scores[0].CountGeki);
        Assert.True(scores[0].Owned);
    }

    [Fact]
    public void LocalRecentPlaysService_ReadsScoresDbAndOsuDb20250107()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuOverlayDbTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        static void WriteOsuString(BinaryWriter bw, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                bw.Write((byte)0x00);
                return;
            }
            bw.Write((byte)0x0b);
            var bytes = Encoding.UTF8.GetBytes(value);
            var len = bytes.Length;
            while (len >= 0x80)
            {
                bw.Write((byte)((len & 0x7F) | 0x80));
                len >>= 7;
            }
            bw.Write((byte)len);
            bw.Write(bytes);
        }

        const string md5 = "b1eb6d6f2de03ef0eb8001bbd927d313";
        try
        {
            // Write minimal valid scores.db
            using (var bw = new BinaryWriter(File.Create(Path.Combine(tempRoot, "scores.db"))))
            {
                bw.Write(20250107); // version
                bw.Write(1);        // 1 beatmap
                WriteOsuString(bw, md5);
                bw.Write(1);        // 1 score
                bw.Write((byte)3);  // mania
                bw.Write(20250107); // score version
                WriteOsuString(bw, md5);
                WriteOsuString(bw, "Player7K");
                WriteOsuString(bw, "replaymd5");
                bw.Write((ushort)400); // 300
                bw.Write((ushort)10);  // 100
                bw.Write((ushort)2);   // 50
                bw.Write((ushort)550); // geki (MAX)
                bw.Write((ushort)30);  // katu (200)
                bw.Write((ushort)3);   // miss
                bw.Write(945000);      // total score
                bw.Write((ushort)712); // max combo
                bw.Write(false);       // perfect
                bw.Write(1 << 6);      // DT mod
                WriteOsuString(bw, ""); // lifebar
                bw.Write(new DateTime(2026, 12, 20, 15, 0, 0, DateTimeKind.Utc).Ticks);
                bw.Write(0);           // replay length
                bw.Write(123456789L);  // online score id
            }

            // Write minimal valid osu!.db (version 20250107 with Int-Float star ratings)
            using (var bw = new BinaryWriter(File.Create(Path.Combine(tempRoot, "osu!.db"))))
            {
                bw.Write(20250107);
                bw.Write(1);
                bw.Write(true);
                bw.Write(0L);
                WriteOsuString(bw, "Player7K");
                bw.Write(1); // 1 beatmap

                WriteOsuString(bw, "Xyris");
                WriteOsuString(bw, "Xyris");
                WriteOsuString(bw, "FOXGLOVE");
                WriteOsuString(bw, "FOXGLOVE");
                WriteOsuString(bw, "Critical_Star");
                WriteOsuString(bw, "Insane");
                WriteOsuString(bw, "audio.mp3");
                WriteOsuString(bw, md5);
                WriteOsuString(bw, "map.osu");
                bw.Write((byte)4); // ranked
                bw.Write((ushort)500);
                bw.Write((ushort)100);
                bw.Write((ushort)0);
                bw.Write(0L);
                bw.Write(9.0f); bw.Write(7.0f); bw.Write(7.0f); bw.Write(8.0f); // AR CS HP OD
                bw.Write(1.4d); // slider velocity

                // 4 star rating maps (osu, taiko, catch, mania) using 20250107 Int-Float (0x0c)
                for (var modeIdx = 0; modeIdx < 4; modeIdx++)
                {
                    if (modeIdx == 3)
                    {
                        bw.Write(1);
                        bw.Write((byte)0x08);
                        bw.Write(0); // nomod
                        bw.Write((byte)0x0c);
                        bw.Write(6.25f);
                    }
                    else
                    {
                        bw.Write(0);
                    }
                }

                bw.Write(150); bw.Write(160); bw.Write(30000); // drain, total, preview
                bw.Write(0); // 0 timing points
                bw.Write(5798751); // beatmapId
                bw.Write(2595865); // beatmapsetId
                bw.Write(0); // threadId
                bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)4);
                bw.Write((short)0);
                bw.Write(0.7f);
                bw.Write((byte)3); // mania
                WriteOsuString(bw, "");
                WriteOsuString(bw, "");
                bw.Write((short)0);
                WriteOsuString(bw, "");
                bw.Write(false);
                bw.Write(0L);
                bw.Write(false);
                WriteOsuString(bw, "2595865 Xyris - FOXGLOVE");
                bw.Write(0L);
                bw.Write(false); bw.Write(false); bw.Write(false); bw.Write(false); bw.Write(false);
                bw.Write(0);
                bw.Write((byte)24);
            }

            var plays = LocalRecentPlaysService.ReadRecentLocalScores(tempRoot, 10);
            Assert.Single(plays);
            Assert.Equal("FOXGLOVE", plays[0].Title);
            Assert.Equal("Xyris", plays[0].Artist);
            Assert.Equal("Insane", plays[0].Version);
            Assert.Equal(2595865, plays[0].BeatmapsetId);
            Assert.Equal(6.25, plays[0].DifficultyRating);
            Assert.Equal("S", plays[0].Rank);
            Assert.Contains("DT", plays[0].Mods);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void BeatmapPpEstimator_ComputesPlausibleStarAndPpAcrossModesAndMods()
    {
        var stdDiff = new BeatmapDifficulty
        {
            ModeInt = 0,
            DifficultyRating = 6.0,
            Ar = 9.2,
            Cs = 4.0,
            Od = 8.5,
            Hp = 6.0,
            TotalLength = 180,
            CountCircles = 450,
            CountSliders = 320,
            CountSpinners = 2,
        };

        var nm = BeatmapPpEstimator.Estimate(stdDiff);
        var dt = BeatmapPpEstimator.Estimate(stdDiff, new ModFlags(Hd: true, Dt: true));

        Assert.Equal(6.0, nm.AdjustedStars);
        Assert.InRange(nm.Ss, 180, 480);
        Assert.True(nm.Ss > nm.Acc99 && nm.Acc99 > nm.Acc98 && nm.Acc98 > nm.Acc95);
        Assert.True(dt.AdjustedStars > nm.AdjustedStars);
        Assert.True(dt.Ss > nm.Ss);

        var maniaDiff = new BeatmapDifficulty
        {
            ModeInt = 3,
            DifficultyRating = 6.5,
            Cs = 7.0,
            Od = 8.0,
            TotalLength = 160,
            CountCircles = 900,
            CountSliders = 300,
        };
        var maniaPp = BeatmapPpEstimator.Estimate(maniaDiff);
        Assert.InRange(maniaPp.Ss, 350, 750);
        Assert.True(maniaPp.Ss > maniaPp.Acc98);
    }

    [Fact]
    public void LiveTelemetryService_ParsesTosuV2AndGosumemoryPayloads()
    {
        Assert.Equal("ws://127.0.0.1:24050", LiveTelemetryService.ToWebSocketBase("http://127.0.0.1:24050/"));

        const string tosuV2Json = """
        {
          "state": { "number": 2, "name": "play" },
          "beatmap": {
            "stats": {
              "stars": { "live": 6.42, "total": 6.85 },
              "cs": { "original": 7, "converted": 7 }
            }
          },
          "play": {
            "mode": { "number": 3, "name": "mania" },
            "mods": { "name": "DT" },
            "accuracy": 98.45,
            "combo": { "current": 412, "max": 600 },
            "hits": { "geki": 310, "300": 95, "katu": 12, "100": 4, "50": 1, "0": 2, "sliderBreaks": 0, "unstableRate": 82.4 },
            "pp": { "current": 345.6, "fc": 402.1 }
          },
          "performance": {
            "accuracy": { "100": 480.0, "99": 450.0, "98": 420.0, "95": 350.0 }
          }
        }
        """;

        var t2 = LiveTelemetryService.ParseTelemetryJson(tosuV2Json, "tosu v2");
        Assert.NotNull(t2);
        Assert.True(t2!.Connected);
        Assert.True(t2.IsPlayingOrResults);
        Assert.Equal(3, t2.ModeInt);
        Assert.Equal(6.42, t2.LiveStars);
        Assert.Equal(6.85, t2.TotalStars);
        Assert.Equal("DT", t2.ActiveMods);
        Assert.Equal(7, t2.KeyCount);
        Assert.Equal(82.4, t2.UnstableRate);
        Assert.Equal(345.6, t2.CurrentPp);
        Assert.Equal(402.1, t2.FcPp);
        Assert.Equal(480.0, t2.SsPp);
        Assert.Equal(310, t2.CountGeki);
        Assert.Equal(95, t2.Count300);
        Assert.Equal(12, t2.CountKatu);
        Assert.Equal(2, t2.CountMiss);

        const string gosuJson = """
        {
          "menu": {
            "state": 2,
            "gameMode": 0,
            "mods": { "str": "HDDT" },
            "bm": { "stats": { "SR": 5.91, "fullSR": 6.12, "CS": 4.0 } },
            "pp": { "100": 510, "99": 470, "98": 440, "95": 380 }
          },
          "gameplay": {
            "gameMode": 0,
            "accuracy": 99.12,
            "combo": { "current": 250, "max": 300 },
            "hits": { "300": 240, "100": 8, "50": 1, "0": 1, "sliderBreaks": 1, "unstableRate": 91.2 },
            "pp": { "current": 288.4, "fc": 395.9 }
          }
        }
        """;

        var g = LiveTelemetryService.ParseTelemetryJson(gosuJson, "gosumemory");
        Assert.NotNull(g);
        Assert.Equal(0, g!.ModeInt);
        Assert.Equal(5.91, g.LiveStars);
        Assert.Equal(6.12, g.TotalStars);
        Assert.Equal("HDDT", g.ActiveMods);
        Assert.Equal(91.2, g.UnstableRate);
        Assert.Equal(288.4, g.CurrentPp);
        Assert.Equal(395.9, g.FcPp);
        Assert.Equal(240, g.Count300);
        Assert.Equal(1, g.CountMiss);
        Assert.Equal(1, g.SliderBreaks);
    }

    [Fact]
    public void TosuProcessManager_ResolvesPathAndWritesSilentSafeEnv()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "OsuOverlayTosu_" + Guid.NewGuid().ToString("N"));
        var tosuDir = Path.Combine(tempRoot, "tools", "tosu");
        Directory.CreateDirectory(tosuDir);
        var fakeExe = Path.Combine(tosuDir, "tosu.exe");
        File.WriteAllText(fakeExe, "stub");
        File.WriteAllText(Path.Combine(tosuDir, "tosu.env"), "OPEN_DASHBOARD_ON_STARTUP=true\nENABLE_INGAME_OVERLAY=true\nSERVER_PORT=24050\n");

        try
        {
            var resolved = TosuProcessManager.ResolveTosuExecutablePath(null, tempRoot);
            Assert.Equal(Path.GetFullPath(fakeExe), resolved);

            TosuProcessManager.EnsureSilentSafeTosuEnv(fakeExe, "http://127.0.0.1:24055");
            var envText = File.ReadAllText(Path.Combine(tosuDir, "tosu.env"));
            Assert.Contains("OPEN_DASHBOARD_ON_STARTUP=false", envText);
            Assert.Contains("ENABLE_INGAME_OVERLAY=false", envText);
            Assert.Contains("SERVER_PORT=24055", envText);

            // OneDrive & Temp paths must be detected as blocked and staged into a local folder
            Assert.True(TosuProcessManager.IsBlockedRuntimePath(@"C:\Users\Demo\OneDrive\Desktop\OSU\tools\tosu\tosu.exe"));
            Assert.True(TosuProcessManager.IsBlockedRuntimePath(fakeExe)); // inside Temp
            Assert.False(TosuProcessManager.IsBlockedRuntimePath(@"C:\Users\Demo\AppData\Local\OsuBeatOverlay\tosu\tosu.exe"));

            var stagingDir = Path.Combine(tempRoot, "staged_local");
            var stagedPath = TosuProcessManager.PrepareRuntimeExecutablePath(fakeExe, stagingDir);
            Assert.Equal(Path.Combine(stagingDir, "tosu.exe"), stagedPath);
            Assert.True(File.Exists(stagedPath));
            Assert.Equal("stub", File.ReadAllText(stagedPath));

            // Opt-in Exclusive Fullscreen mode enables tosu's In-Game Overlay and exports static HUD widget
            TosuProcessManager.EnsureSilentSafeTosuEnv(stagedPath, "http://127.0.0.1:24055", enableIngameOverlay: true);
            var optInEnv = File.ReadAllText(Path.Combine(stagingDir, "tosu.env"));
            Assert.Contains("ENABLE_INGAME_OVERLAY=true", optInEnv);
            Assert.Contains("OPEN_DASHBOARD_ON_STARTUP=false", optInEnv);

            var hudDir = TosuIngameHudExporter.EnsureIngameHudAssets(stagedPath, new AppSettings
            {
                AccentHue = 193,
                LiveHudShowInMenu = true,
                LiveHudOpacity = 0.85,
            });
            Assert.True(File.Exists(Path.Combine(hudDir, "metadata.txt")));
            Assert.True(File.Exists(Path.Combine(hudDir, "index.html")));
            var hudCfg = File.ReadAllText(Path.Combine(hudDir, "hud-config.json"));
            Assert.Contains("\"accentHue\": 193", hudCfg);
            Assert.Contains("\"showInMenu\": true", hudCfg);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void LiveTelemetryService_DetectsExclusiveFullscreenFlag()
    {
        const string fsJson = """
        {
          "state": { "number": 2, "name": "play" },
          "settings": {
            "mode": { "number": 3, "name": "mania" },
            "resolution": { "fullscreen": true, "width": 1920, "height": 1080 }
          },
          "play": {
            "mode": { "number": 3, "name": "mania" },
            "accuracy": 99.1,
            "hits": { "geki": 100, "300": 20, "katu": 2, "100": 0, "50": 0, "0": 0 },
            "pp": { "current": 210.5, "fc": 210.5 }
          }
        }
        """;

        var parsed = LiveTelemetryService.ParseTelemetryJson(fsJson, "tosu v2");
        Assert.NotNull(parsed);
        Assert.True(parsed!.OsuFullscreen);
    }

    [Fact]
    public void LiveTelemetryService_ParsesStrainGraphHitErrorsAndProfileSnapshot()
    {
        const string json = """
        {
          "state": { "number": 2, "name": "play" },
          "profile": { "name": "Player9K", "pp": 9296.5, "globalRank": 9520, "mode": { "number": 3, "name": "mania" } },
          "beatmap": {
            "id": 5088628,
            "set": 2312406,
            "checksum": "abc123456",
            "title": "Midnight Reflection",
            "artist": "NOMELON NOLEMON",
            "version": "OMEGA",
            "time": { "live": 100000, "firstObject": 0, "lastObject": 200000, "mp3Length": 205000 },
            "stats": { "stars": { "live": 5.5, "total": 5.87 }, "cs": { "original": 4, "converted": 4 } }
          },
          "play": {
            "mode": { "number": 3, "name": "mania" },
            "failed": false,
            "score": 812000,
            "accuracy": 97.5,
            "hitErrorArray": [-12, -8, -4, 2, -6],
            "rank": { "current": "S" },
            "hits": { "geki": 400, "300": 100, "katu": 10, "100": 2, "50": 0, "0": 1 },
            "pp": { "current": 280.4, "fc": 350.0 }
          },
          "performance": {
            "accuracy": { "100": 407.6 },
            "graph": {
              "series": [{ "name": "strains", "data": [1, 4, 8, 12, 20, 15, 30, 18, 10, 5] }]
            }
          }
        }
        """;

        var t = LiveTelemetryService.ParseTelemetryJson(json, "tosu v2");
        Assert.NotNull(t);
        Assert.Equal(2312406, t!.BeatmapsetId);
        Assert.Equal(5088628, t.BeatmapId);
        Assert.Equal("Midnight Reflection", t.BeatmapTitle);
        Assert.InRange(t.MapProgressRatio, 0.49, 0.51);
        Assert.Equal(48, t.StrainPoints.Length);
        Assert.Contains(t.StrainPoints, v => v > 0.8);
        Assert.Equal(5, t.HitErrors.Length);
        Assert.Equal(-5.6, t.MeanHitErrorMs);
        Assert.Equal("Player9K", t.ProfileName);
        Assert.Equal(9296.5, t.ProfilePp);
        Assert.Equal(9520, t.ProfileGlobalRank);
        Assert.Equal("S", t.Grade);
    }

    [Fact]
    public void SessionTrackerService_TracksPassRetryPpDeltaAndBestPlay()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"OsuSessionTest_{Guid.NewGuid():N}.json");
        try
        {
            var tracker = new SessionTrackerService(tempFile, initialDailyPpGoal: 30);

            // Baseline profile snapshot
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 5,
                ProfileName = "Tester",
                ProfilePp = 5000.0,
                ProfileGlobalRank = 20000,
                ProfileModeInt = 3,
            });

            // Enter gameplay then reach Results Screen (PASS)
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 2,
                ModeInt = 3,
                BeatmapsetId = 1001,
                BeatmapId = 2001,
                BeatmapTitle = "Test Song",
                BeatmapVersion = "4K Hard",
                TotalStars = 5.4,
                KeyCount = 4,
                MapCurrentMs = 15000,
                CurrentPp = 240.0,
                Accuracy = 98.2,
                Count300 = 200,
            });
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 7,
                ModeInt = 3,
                BeatmapsetId = 1001,
                BeatmapId = 2001,
                BeatmapTitle = "Test Song",
                BeatmapVersion = "4K Hard",
                TotalStars = 5.4,
                Score = 950000,
                CurrentPp = 256.5,
                Accuracy = 98.5,
                Grade = "S",
                CountGeki = 500,
                Count300 = 150,
                ProfileName = "Tester",
                ProfilePp = 5018.5,
                ProfileGlobalRank = 19720,
                ProfileModeInt = 3,
            });

            var snap = tracker.GetSnapshot();
            Assert.Equal(1, snap.TotalPlays);
            Assert.Equal(1, snap.PassCount);
            Assert.Equal(18.5, snap.PpDelta);
            Assert.Equal(280, snap.RankDelta);
            Assert.NotNull(snap.BestPlay);
            Assert.Equal(256.5, snap.BestPlay!.Pp);
            Assert.Equal("S", snap.BestPlay.Grade);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void MultiplayerWatcherService_DetectsMissingMapOnceAndSkipsOwned()
    {
        var watcher = new MultiplayerWatcherService();
        var detected = new List<(long SetId, long BmId)>();
        watcher.MissingBeatmapDetected += (s, b) => detected.Add((s, b));

        var owned = new HashSet<long> { 111 };

        // Owned map in lobby -> ignored
        watcher.OnTelemetry(
            new LiveGameplayTelemetry { Connected = true, GameState = 12, BeatmapsetId = 111, BeatmapId = 1110 },
            "Toast",
            id => owned.Contains(id),
            _ => false);
        Assert.Empty(detected);

        // Missing map in lobby -> detected once
        watcher.OnTelemetry(
            new LiveGameplayTelemetry { Connected = true, GameState = 12, BeatmapsetId = 222, BeatmapId = 2220 },
            "Toast",
            id => owned.Contains(id),
            _ => false);
        watcher.OnTelemetry(
            new LiveGameplayTelemetry { Connected = true, GameState = 12, BeatmapsetId = 222, BeatmapId = 2220 },
            "Toast",
            id => owned.Contains(id),
            _ => false);

        Assert.Single(detected);
        Assert.Equal((222L, 2220L), detected[0]);
    }

    [Fact]
    public void MapRecommenderService_ComputesSkillDnaAndRanksUnownedCandidates()
    {
        var topPlays = new List<OsuScoreItem>
        {
            new() { DifficultyRating = 6.0, Bpm = 175, Pp = 380 },
            new() { DifficultyRating = 6.2, Bpm = 185, Pp = 400 },
            new() { DifficultyRating = 6.4, Bpm = 195, Pp = 420 },
        };

        var farmDna = MapRecommenderService.BuildSkillDna("Tester", "mania", "farm", topPlays, keyCountFilter: 4);
        Assert.Equal(3, farmDna.ModeInt);
        Assert.Equal(6.2, farmDna.ComfortStars);
        Assert.Equal(400, farmDna.TargetPp);
        Assert.True(farmDna.MinTargetStars < 6.2 && farmDna.MaxTargetStars > 6.2);

        var pushDna = MapRecommenderService.BuildSkillDna("Tester", "mania", "push", topPlays, keyCountFilter: 4);
        Assert.True(pushDna.MinTargetStars > farmDna.ComfortStars);

        var candidates = new List<BeatmapsetItem>
        {
            new()
            {
                Id = 9001,
                Title = "Owned Map",
                Owned = true,
                Bpm = 180,
                Beatmaps = [new BeatmapDifficulty { Id = 1, ModeInt = 3, DifficultyRating = 6.2, Cs = 4, Od = 8, CountCircles = 900, TotalLength = 150 }],
            },
            new()
            {
                Id = 9002,
                Title = "Great 4K Farm",
                Owned = false,
                Bpm = 185,
                FavouriteCount = 500,
                Beatmaps = [new BeatmapDifficulty { Id = 2, Version = "4K Insane", ModeInt = 3, DifficultyRating = 6.25, Cs = 4, Od = 8, CountCircles = 900, TotalLength = 150 }],
            },
            new()
            {
                Id = 9003,
                Title = "Wrong Key Count 7K",
                Owned = false,
                Bpm = 185,
                Beatmaps = [new BeatmapDifficulty { Id = 3, Version = "7K", ModeInt = 3, DifficultyRating = 6.25, Cs = 7, Od = 8, CountCircles = 900, TotalLength = 150 }],
            },
        };

        var ranked = MapRecommenderService.ScoreAndRankCandidates(candidates, farmDna, "farm", keyCountFilter: 4, id => id == 9001);
        Assert.Single(ranked);
        Assert.Equal(9002, ranked[0].Beatmapset.Id);
        Assert.Contains("4K", ranked[0].MatchReason);
    }

    [Fact]
    public void LiveTelemetryService_ParsesTosuV2SongSelectAndResultsMode()
    {
        // Real tosu v4.27.0 Song Select payload: play.mode.number resets to 0 while settings.mode & beatmap.mode are 3 (mania)
        const string songSelectJson = """
        {
          "state": { "number": 5, "name": "selectPlay" },
          "settings": { "mode": { "number": 3, "name": "mania" } },
          "beatmap": {
            "mode": { "number": 3, "name": "mania" },
            "stats": {
              "stars": { "live": 0, "total": 5.87 },
              "cs": { "original": 4, "converted": 4 }
            }
          },
          "play": {
            "mode": { "number": 0, "name": "osu" },
            "accuracy": 100,
            "hits": { "0": 0, "50": 0, "100": 0, "300": 0, "geki": 0, "katu": 0 },
            "pp": { "current": 0, "fc": 0 }
          },
          "performance": {
            "accuracy": { "95": 304.4, "98": 366.19, "99": 386.86, "100": 407.58 }
          }
        }
        """;

        var menu = LiveTelemetryService.ParseTelemetryJson(songSelectJson, "tosu v2");
        Assert.NotNull(menu);
        Assert.Equal(3, menu!.ModeInt);
        Assert.Equal(4, menu.KeyCount);
        Assert.Equal(5.87, menu.TotalStars);
        Assert.Equal(407.6, menu.SsPp);
        Assert.False(menu.IsPlayingOrResults);

        const string resultsJson = """
        {
          "state": { "number": 7, "name": "resultScreen" },
          "settings": { "mode": { "number": 3, "name": "mania" } },
          "beatmap": {
            "mode": { "number": 3, "name": "mania" },
            "stats": {
              "stars": { "live": 0, "total": 5.87 },
              "cs": { "original": 4, "converted": 4 }
            }
          },
          "play": {
            "mode": { "number": 0, "name": "osu" },
            "score": 0,
            "accuracy": 0,
            "hits": { "0": 0, "50": 0, "100": 0, "300": 0, "geki": 0, "katu": 0 },
            "pp": { "current": 0, "fc": 0 }
          },
          "resultsScreen": {
            "mode": { "number": 3, "name": "mania" },
            "score": 965000,
            "accuracy": 98.12,
            "maxCombo": 1245,
            "mods": { "name": "DT" },
            "hits": { "geki": 810, "300": 210, "katu": 18, "100": 5, "50": 1, "0": 2 },
            "pp": { "current": 371.4, "fc": 390.2 }
          },
          "performance": {
            "accuracy": { "100": 407.58 }
          }
        }
        """;

        var results = LiveTelemetryService.ParseTelemetryJson(resultsJson, "tosu v2");
        Assert.NotNull(results);
        Assert.True(results!.IsPlayingOrResults);
        Assert.Equal(3, results.ModeInt);
        Assert.Equal("DT", results.ActiveMods);
        Assert.Equal(371.4, results.CurrentPp);
        Assert.Equal(390.2, results.FcPp);
        Assert.Equal(98.12, results.Accuracy);
        Assert.Equal(810, results.CountGeki);
        Assert.Equal(2, results.CountMiss);
    }

    [Fact]
    public void LiveTelemetryService_ParsesPreciseHitErrorsAndCountryLeaderboard()
    {
        const string preciseJson = """
        {
          "keys": { "k1": { "isPressed": false, "count": 42 } },
          "hitErrors": [-14, -6, 2, 8, -10, 999],
          "tourney": []
        }
        """;

        var (errs, meanMs) = LiveTelemetryService.ParsePreciseHitErrorsJson(preciseJson);
        Assert.Equal(5, errs.Length); // 999 filtered out (> 250ms)
        Assert.Equal(-4.0, Math.Round(meanMs, 1));

        const string tosuV2PlayJson = """
        {
          "state": { "number": 2, "name": "play" },
          "settings": {
            "mode": { "number": 3, "name": "mania" },
            "leaderboard": { "visible": true, "type": { "number": 4, "name": "country" } }
          },
          "profile": {
            "name": "thienthedude",
            "countryCode": { "number": 238, "name": "VN" },
            "pp": 5200.5,
            "globalRank": 12000
          },
          "leaderboard": [
            { "position": 1, "name": "TopVN", "score": 995000, "combo": { "current": 800, "max": 900 }, "mods": { "name": "NM" }, "accuracy": 99.6 },
            { "position": 7, "name": "thienthedude", "score": 912000, "combo": { "current": 400, "max": 620 }, "mods": { "name": "DT" }, "accuracy": 97.2 }
          ],
          "beatmap": { "id": 1118574, "set": 527220, "checksum": "md5jomanda", "title": "JOMANDA" },
          "play": {
            "mode": { "number": 3, "name": "mania" },
            "playerName": "thienthedude",
            "score": 912000,
            "accuracy": 97.2,
            "hits": { "geki": 300, "300": 100, "katu": 10, "100": 2, "50": 0, "0": 1 },
            "pp": { "current": 220.0, "fc": 250.0 }
          }
        }
        """;

        var live = LiveTelemetryService.ParseTelemetryJson(tosuV2PlayJson, "tosu v2", errs, meanMs, preciseConnected: true);
        Assert.NotNull(live);
        Assert.True(live!.PreciseConnected);
        Assert.Equal(5, live.HitErrors.Length);
        Assert.Equal(-4.0, live.MeanHitErrorMs);
        Assert.Equal("VN", live.ProfileCountryCode);
        Assert.Equal("country", live.LeaderboardType);
        Assert.Equal(7, live.InGameRank);
        Assert.Equal(912000, live.InGameScore);
        Assert.Equal(2, live.InGameLeaderboardSlots.Count);

        // In Song Select (state=5), HitErrors must clear cleanly
        var menuJson = tosuV2PlayJson.Replace("\"number\": 2, \"name\": \"play\"", "\"number\": 5, \"name\": \"selectPlay\"");
        var menu = LiveTelemetryService.ParseTelemetryJson(menuJson, "tosu v2", errs, meanMs, preciseConnected: true);
        Assert.NotNull(menu);
        Assert.Empty(menu!.HitErrors);
    }

    [Fact]
    public void CountryRankingService_ComputesExactCountryRanksAndLocalPbGaps()
    {
        const string samplePublicScores = """
        {
          "scores": [
            {
              "classic_total_score": 998000,
              "accuracy": 0.9992,
              "pp": 410.5,
              "max_combo": 1500,
              "rank": "X",
              "mods": [{ "acronym": "CL" }],
              "user_id": 101,
              "user": { "id": 101, "username": "KoreaAce", "country_code": "KR", "country": { "code": "KR", "name": "South Korea" } }
            },
            {
              "classic_total_score": 994000,
              "accuracy": 0.9955,
              "pp": 395.0,
              "max_combo": 1480,
              "rank": "S",
              "mods": [{ "acronym": "HD" }, { "acronym": "CL" }],
              "user_id": 202,
              "user": { "id": 202, "username": "VNKing", "country_code": "VN", "country": { "code": "VN", "name": "Vietnam" } }
            },
            {
              "classic_total_score": 989000,
              "accuracy": 0.9910,
              "pp": 378.2,
              "max_combo": 1410,
              "rank": "S",
              "mods": [{ "acronym": "CL" }],
              "user_id": 303,
              "user": { "id": 303, "username": "thienthedude", "country_code": "VN", "country": { "code": "VN", "name": "Vietnam" } }
            }
          ]
        }
        """;

        using var doc = System.Text.Json.JsonDocument.Parse(samplePublicScores);
        var parsedGlobal = CountryRankingService.ParseBeatmapScoresJson(doc.RootElement, classicOnly: true);
        Assert.Equal(3, parsedGlobal.Count);
        Assert.Equal("SS", parsedGlobal[0].Rank); // X normalized to SS
        Assert.Empty(parsedGlobal[0].Mods); // CL skipped
        Assert.Equal(["HD"], parsedGlobal[1].Mods);

        // Case 1: User directly inside Top 50 Global -> exact Country Rank #2 VN (#3 Global) + exact gap to #1 VN
        var req = new BeatmapCountryRankingRequest { BeatmapId = 1118574, Mode = "mania", CountryCode = "vn", Username = "thienthedude" };
        var resMatched = CountryRankingService.BuildCountryRankingResult(req, "mania", 3, "VN", "thienthedude", parsedGlobal, localPb: null, telemetry: null);
        Assert.Equal(2, resMatched.CountryScores.Count);
        Assert.Equal(2, resMatched.MyCountryRank);
        Assert.Equal(3, resMatched.MyGlobalRank);
        Assert.Equal("top50_match", resMatched.MyRankSource);
        Assert.Equal(5001, resMatched.PointsToNextCountryRank);
        Assert.Equal("VNKing", resMatched.NextCountryTargetName);
        Assert.Equal(1, resMatched.NextCountryTargetRank);

        // Case 2: User outside Top 50 Global, compared against local scores.db PB
        var localPb = new LocalRecentPlayItem
        {
            BeatmapId = 1118574,
            PlayerName = "OtherVNPlayer",
            Score = 950000,
            Accuracy = 96.4,
            Rank = "S",
            MaxCombo = 900,
        };
        var resLocal = CountryRankingService.BuildCountryRankingResult(req, "mania", 3, "VN", "OtherVNPlayer", parsedGlobal, localPb, telemetry: null);
        Assert.Null(resLocal.MyCountryRank);
        Assert.Equal("local_pb", resLocal.MyRankSource);
        Assert.Equal(950000, resLocal.MyBestScore!.Score);
        Assert.Equal(39001, resLocal.PointsToNextCountryRank); // 989000 - 950000 + 1
        Assert.Equal("thienthedude", resLocal.NextCountryTargetName);
        Assert.Equal(39001, resLocal.PointsToTop50Global);

        // Case 3: Supporter user with tosu in-game Country leaderboard active -> exact rank #14 VN
        var tosuTelemetry = new LiveGameplayTelemetry
        {
            Connected = true,
            BeatmapId = 1118574,
            ProfileName = "OtherVNPlayer",
            ProfileCountryCode = "VN",
            LeaderboardType = "country",
            InGameRank = 14,
            InGameScore = 950000,
        };
        var resTosu = CountryRankingService.BuildCountryRankingResult(req, "mania", 3, "VN", "OtherVNPlayer", parsedGlobal, localPb, tosuTelemetry);
        Assert.True(resTosu.HasTosuCountryData);
        Assert.Equal(14, resTosu.MyCountryRank);
        Assert.Equal("tosu_ingame_country", resTosu.MyRankSource);
    }

    [Fact]
    public void TosuIngameHudExporter_IncludesPreciseHitErrorAndStrainGraph()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "OsuHudProExport_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var fakeTosu = Path.Combine(tempDir, "tosu.exe");
        File.WriteAllText(fakeTosu, "stub");
        try
        {
            var dir = TosuIngameHudExporter.EnsureIngameHudAssets(fakeTosu, new AppSettings
            {
                LiveHudShowStrainGraph = true,
                LiveHudShowHitError = true,
            });
            var html = File.ReadAllText(Path.Combine(dir, "index.html"));
            var meta = File.ReadAllText(Path.Combine(dir, "metadata.txt"));
            Assert.Contains("Version: 1.3.3", meta);
            Assert.Contains("/websocket/v2/precise", html);
            Assert.Contains("songRow", html);
            Assert.Contains("hitErrorBox", html);
            Assert.Contains("strainBox", html);
            Assert.Contains("strainContour", html);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void LiveTelemetryService_DoesNotFallbackOnBootConnectionRefusedAndParsesGosumemoryMetadata()
    {
        // Boot-time ConnectionRefused or connect timeout must NOT fall back to legacy /ws
        var connRefused = new System.Net.WebSockets.WebSocketException(
            "Unable to connect",
            new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused));
        Assert.False(LiveTelemetryService.ShouldFallbackToLegacyEndpoint(connRefused));
        Assert.False(LiveTelemetryService.ShouldFallbackToLegacyEndpoint(new TaskCanceledException()));

        // Genuine legacy gosumemory rejecting /websocket/v2 with HTTP status SHOULD fall back to /ws
        var httpRejected = new System.Net.WebSockets.WebSocketException("The server returned status code '404' when status code '101' was expected.");
        Assert.True(LiveTelemetryService.ShouldFallbackToLegacyEndpoint(httpRejected));

        // Even when using legacy gosumemory schema, metadata & strains must parse cleanly (never Unknown Beatmap)
        const string gosuFullJson = """
        {
          "menu": {
            "state": 2,
            "gameMode": 3,
            "mods": { "str": "DT" },
            "bm": {
              "id": 3479987,
              "set": 1703216,
              "md5": "e9a5535c82e0a83887b4bb0c4569befe",
              "time": { "firstObj": 2000, "current": 75000, "full": 148000, "mp3": 154000 },
              "metadata": { "artist": "Plum", "title": "Terrasphere", "mapper": "TakJun", "difficulty": "Galaxy" },
              "stats": { "SR": 4.48, "fullSR": 4.48, "CS": 7.0 }
            },
            "pp": { "100": 320, "99": 290, "98": 265, "95": 210, "strains": [10, 20, 45, 30, 60, 80, 50, 25] }
          },
          "gameplay": {
            "gameMode": 3,
            "name": "thienthedude",
            "score": 812000,
            "accuracy": 95.4,
            "combo": { "current": 220, "max": 350 },
            "hits": { "geki": 300, "300": 200, "katu": 30, "100": 5, "50": 1, "0": 2, "grade": { "current": "S" } },
            "pp": { "current": 195.2, "fc": 240.0 }
          }
        }
        """;

        var parsed = LiveTelemetryService.ParseTelemetryJson(gosuFullJson, "gosumemory");
        Assert.NotNull(parsed);
        Assert.Equal(3479987, parsed!.BeatmapId);
        Assert.Equal(1703216, parsed.BeatmapsetId);
        Assert.Equal("Terrasphere", parsed.BeatmapTitle);
        Assert.Equal("Plum", parsed.BeatmapArtist);
        Assert.Equal("Galaxy", parsed.BeatmapVersion);
        Assert.Equal("S", parsed.Grade);
        Assert.Equal(812000, parsed.Score);
        Assert.Equal(48, parsed.StrainPoints.Length);
    }

    [Fact]
    public void SessionTrackerService_FallsBackToWindowTitleAndPreservesBeatmapTitleAcrossTransitions()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"OsuSessionFallback_{Guid.NewGuid():N}.json");
        try
        {
            var tracker = new SessionTrackerService(tempFile, initialDailyPpGoal: 25);

            // Frame 1: Playing with empty telemetry title, but osu! window title has full map name
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 2,
                ModeInt = 3,
                TotalStars = 4.48,
                KeyCount = 7,
                CurrentPp = 150.0,
                Accuracy = 96.5,
                CountGeki = 200,
                Count300 = 100,
            }, fallbackWindowTitle: "Plum - Terrasphere [Galaxy]");

            // Frame 2: Results screen arrives with blank title
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 7,
                ModeInt = 3,
                TotalStars = 4.48,
                KeyCount = 7,
                CurrentPp = 192.0,
                Accuracy = 96.83,
                Grade = "S",
                CountGeki = 500,
                Count300 = 300,
                CountMiss = 12,
                Score = 910000,
            });

            var snap = tracker.GetSnapshot();
            Assert.NotNull(snap.BestPlay);
            Assert.Equal("Terrasphere", snap.BestPlay!.Title);
            Assert.Equal("Plum", snap.BestPlay.Artist);
            Assert.Equal("Galaxy", snap.BestPlay.Version);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SessionTrackerService_DistinguishesPassFailQuitAndRetryAccurately()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"OsuSessionOutcomes_{Guid.NewGuid():N}.json");
        try
        {
            var tracker = new SessionTrackerService(tempFile, initialDailyPpGoal: 25);

            // 1) FAIL: alive HP -> HP drops to 0 / IsFailed = true -> exits to Song Select
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 2,
                ModeInt = 3,
                BeatmapId = 1001,
                BeatmapTitle = "Fail Song",
                HealthHp = 85.0,
                MapCurrentMs = 30000,
                MapProgressRatio = 0.42,
                CountGeki = 120,
                Count300 = 80,
                CountMiss = 15,
                Accuracy = 91.5,
            });
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 2,
                ModeInt = 3,
                BeatmapId = 1001,
                BeatmapTitle = "Fail Song",
                IsFailed = true,
                HealthHp = 0.0,
                MapCurrentMs = 45000,
                MapProgressRatio = 0.64,
                CountGeki = 150,
                Count300 = 100,
                CountMiss = 35,
                Accuracy = 88.2,
            });
            // Simulate elapsed >= 2s before exiting by waiting 2.1s? Wait — use ResultsScreen with IsFailed=true AND check Fail!
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 7,
                ModeInt = 3,
                BeatmapId = 1001,
                BeatmapTitle = "Fail Song",
                IsFailed = true,
                MapProgressRatio = 0.64,
                CountGeki = 150,
                Count300 = 100,
                CountMiss = 35,
                Accuracy = 88.2,
            });

            // Return to menu
            tracker.OnTelemetry(new LiveGameplayTelemetry { Connected = true, GameState = 5 });

            // 2) PASS: alive HP -> reaches Results Screen with IsFailed = false
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 2,
                ModeInt = 3,
                BeatmapId = 1002,
                BeatmapTitle = "Pass Song",
                HealthHp = 95.0,
                MapProgressRatio = 0.98,
                CountGeki = 400,
                Count300 = 100,
                Accuracy = 98.4,
                CurrentPp = 245.0,
            });
            tracker.OnTelemetry(new LiveGameplayTelemetry
            {
                Connected = true,
                GameState = 7,
                ModeInt = 3,
                BeatmapId = 1002,
                BeatmapTitle = "Pass Song",
                IsFailed = false,
                CountGeki = 400,
                Count300 = 100,
                Accuracy = 98.4,
                CurrentPp = 245.0,
                Score = 960000,
                Grade = "S",
            });

            var snap = tracker.GetSnapshot();
            Assert.Equal(2, snap.TotalPlays);
            Assert.Equal(1, snap.PassCount);
            Assert.Equal(1, snap.FailCount);
            Assert.Equal(0, snap.QuitCount);
            Assert.Equal("Pass", snap.Plays[0].Outcome);
            Assert.Equal(100, snap.Plays[0].ProgressPercent);
            Assert.Equal("Fail", snap.Plays[1].Outcome);
            Assert.Equal("F", snap.Plays[1].Grade);
            Assert.Equal(64, snap.Plays[1].ProgressPercent);

            // 3) Verify LiveTelemetryService parses play.healthBar.normal accurately
            const string hpJson = """
            {
              "state": { "number": 2, "name": "play" },
              "play": {
                "mode": { "number": 3, "name": "mania" },
                "failed": false,
                "healthBar": { "normal": 67.5, "smooth": 69.2 },
                "hits": { "geki": 10, "300": 5 }
              }
            }
            """;
            var parsedHp = LiveTelemetryService.ParseTelemetryJson(hpJson, "tosu v2");
            Assert.NotNull(parsedHp);
            Assert.Equal(67.5, parsedHp!.HealthHp);
            Assert.False(parsedHp.IsFailed);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void TosuUpdaterService_ParsesGithubReleaseAndComparesVersions()
    {
        const string githubReleaseJson = """
        {
          "tag_name": "v4.29.1",
          "html_url": "https://github.com/tosuapp/tosu/releases/tag/v4.29.1",
          "published_at": "2026-12-20T12:00:00Z",
          "assets": [
            { "name": "tosu-linux-v4.29.1.zip", "browser_download_url": "https://github.com/tosuapp/tosu/releases/download/v4.29.1/tosu-linux-v4.29.1.zip" },
            { "name": "tosu-windows-v4.29.1.zip", "browser_download_url": "https://github.com/tosuapp/tosu/releases/download/v4.29.1/tosu-windows-v4.29.1.zip" }
          ]
        }
        """;

        using var doc = System.Text.Json.JsonDocument.Parse(githubReleaseJson);
        var info = TosuUpdaterService.ParseGithubReleaseJson(doc.RootElement, "v4.27.0");
        Assert.Equal("v4.27.0", info.CurrentVersion);
        Assert.Equal("v4.29.1", info.LatestVersion);
        Assert.True(info.UpdateAvailable);
        Assert.Equal("tosu-windows-v4.29.1.zip", info.AssetName);
        Assert.EndsWith("tosu-windows-v4.29.1.zip", info.DownloadUrl);

        var same = TosuUpdaterService.ParseGithubReleaseJson(doc.RootElement, "4.29.1");
        Assert.False(same.UpdateAvailable);
        Assert.True(TosuUpdaterService.IsNewerVersion("v4.30.0", "v4.29.1"));
        Assert.False(TosuUpdaterService.IsNewerVersion("v4.27.0", "v4.29.1"));
    }

    [Fact]
    public void OsuLaunchAutomationService_BuildsValidEvent4688TaskXmlAndPowerShellScripts()
    {
        var xml = OsuLaunchAutomationService.BuildTaskSchedulerXml(
            @"C:\Tools\OsuBeatOverlay\OsuBeatOverlay.exe",
            @"C:\Users\O'Brien\AppData\Local\osu!\osu!.exe",
            @"MYPC\Player");

        var doc = System.Xml.Linq.XDocument.Parse(xml);
        System.Xml.Linq.XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        var sub = doc.Descendants(ns + "Subscription").Single().Value;
        Assert.Contains("EventID=4688", sub);
        Assert.Contains("Microsoft-Windows-Security-Auditing", sub);
        Assert.Contains("NewProcessName", sub);
        Assert.Contains("osu!.exe", sub);

        Assert.Equal("InteractiveToken", doc.Descendants(ns + "LogonType").Single().Value);
        Assert.Equal("LeastPrivilege", doc.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("IgnoreNew", doc.Descendants(ns + "MultipleInstancesPolicy").Single().Value);
        Assert.Equal("PT0S", doc.Descendants(ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("false", doc.Descendants(ns + "DisallowStartIfOnBatteries").Single().Value);
        Assert.Equal("--minimized --auto-exit", doc.Descendants(ns + "Arguments").Single().Value);

        var enableScript = OsuLaunchAutomationService.BuildEnableTaskPowerShellScript(
            @"\OsuBeatOverlay_AutoLaunch_Stable",
            @"C:\Users\Test\auto-launch-task.xml");
        Assert.Contains(OsuLaunchAutomationService.ProcessCreationSubcategoryGuid, enableScript);
        Assert.Contains("schtasks.exe", enableScript);
    }

    [Fact]
    public void OsuLaunchAutomationService_CreatesAndRemovesDesktopShortcut()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "OsuShortcutTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var fakeOverlay = Path.Combine(tempDir, "OsuBeatOverlay.exe");
        var fakeOsu = Path.Combine(tempDir, "osu!.exe");
        File.WriteAllText(fakeOverlay, "stub");
        File.WriteAllText(fakeOsu, "stub");

        try
        {
            var svc = new OsuLaunchAutomationService(isLazerEdition: false, desktopDirOverride: tempDir);
            var createRes = svc.CreateDesktopShortcut(fakeOsu, overlayExeOverride: fakeOverlay);
            Assert.True(createRes.Success, createRes.Message);
            Assert.True(createRes.Status.LaunchShortcutExists);
            Assert.True(File.Exists(svc.DesktopShortcutPath));

            var removeRes = svc.RemoveDesktopShortcut(fakeOsu);
            Assert.True(removeRes.Success);
            Assert.False(removeRes.Status.LaunchShortcutExists);
            Assert.False(File.Exists(svc.DesktopShortcutPath));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void OsuLaunchAutomationService_ShouldAutoExitNowCoversAllEdgeCases()
    {
        // Still running osu! -> never exit
        Assert.False(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: true,
            everSawOsuAlive: true, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.Zero, timeSinceAppStart: TimeSpan.FromMinutes(2)));

        // Within 5s grace period (osu! updater / renderer restart) -> wait
        Assert.False(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: false,
            everSawOsuAlive: true, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.FromSeconds(3), timeSinceAppStart: TimeSpan.FromMinutes(2)));

        // After 5s with osu! closed and Standalone hidden -> EXIT
        Assert.True(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: false,
            everSawOsuAlive: true, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.FromSeconds(6), timeSinceAppStart: TimeSpan.FromMinutes(2)));

        // Standalone window still visible at t+6s -> wait until user closes it, then exit immediately on next check!
        Assert.False(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: false,
            everSawOsuAlive: true, standaloneWindowVisible: true,
            timeSinceOsuLastSeen: TimeSpan.FromSeconds(10), timeSinceAppStart: TimeSpan.FromMinutes(2)));
        Assert.True(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: false,
            everSawOsuAlive: true, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.FromSeconds(12), timeSinceAppStart: TimeSpan.FromMinutes(2)));

        // Launched by Task Scheduler / Shortcut (--auto-exit), osu! aborted before main window ever appeared
        Assert.False(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: false,
            everSawOsuAlive: false, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.Zero, timeSinceAppStart: TimeSpan.FromSeconds(10)));
        Assert.True(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: true, launchedForOsuSession: true, osuCurrentlyAlive: false,
            everSawOsuAlive: false, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.Zero, timeSinceAppStart: TimeSpan.FromSeconds(35)));

        // Manually opened without AutoExitWithOsu -> never exit automatically
        Assert.False(OsuLaunchAutomationService.ShouldAutoExitNow(
            autoExitEnabled: false, launchedForOsuSession: false, osuCurrentlyAlive: false,
            everSawOsuAlive: true, standaloneWindowVisible: false,
            timeSinceOsuLastSeen: TimeSpan.FromMinutes(5), timeSinceAppStart: TimeSpan.FromMinutes(10)));
    }

    private sealed class FakeLauncher : IOsuImportLauncher
    {
        public List<string> Launched { get; } = [];
        public void LaunchOszWithOsu(string osuExePath, string oszFilePath) => Launched.Add(oszFilePath);
    }

    private sealed class FakeMirrorHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
