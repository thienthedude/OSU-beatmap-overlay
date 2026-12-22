using System.IO.Compression;
using System.Net;
using System.Text.Json;

namespace OsuBeatOverlay.Core.Services;

public sealed class TosuReleaseInfo
{
    public string CurrentVersion { get; set; } = string.Empty;
    public string LatestVersion { get; set; } = string.Empty;
    public bool UpdateAvailable { get; set; }
    public string DownloadUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public string ReleasePageUrl { get; set; } = "https://github.com/tosuapp/tosu/releases/latest";
    public string PublishedAt { get; set; } = string.Empty;
    public string? Error { get; set; }
}

public sealed class TosuUpdateInstallResult
{
    public bool Success { get; set; }
    public string InstalledVersion { get; set; } = string.Empty;
    public string InstalledExePath { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// Checks and installs the latest official Windows x64 build of `tosu` directly from
/// GitHub Releases (`tosuapp/tosu`), keeping Live HUD Pro working smoothly after osu!lazer updates.
/// </summary>
public sealed class TosuUpdaterService : IDisposable
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/tosuapp/tosu/releases/latest";
    private const string UserAgent = "OsuBeatOverlay/1.4 (https://github.com/thienthedude/OSU-beatmap-overlay)";

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public TosuUpdaterService(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
                AllowAutoRedirect = true,
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(45),
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            _ownsHttp = true;
        }
    }

    public async Task<TosuReleaseInfo> CheckLatestReleaseAsync(string currentVersion, CancellationToken ct = default)
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            return ParseGithubReleaseJson(doc.RootElement, normalizedCurrent);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new TosuReleaseInfo
            {
                CurrentVersion = normalizedCurrent,
                Error = $"Không thể kiểm tra bản tosu mới từ GitHub: {ex.Message}",
            };
        }
    }

    public async Task<TosuUpdateInstallResult> DownloadAndInstallLatestAsync(
        string targetStagingDir,
        string currentVersion,
        Action stopRunningTosuAction,
        CancellationToken ct = default)
    {
        var info = await CheckLatestReleaseAsync(currentVersion, ct);
        if (!string.IsNullOrWhiteSpace(info.Error))
        {
            return new TosuUpdateInstallResult { Success = false, Message = info.Error };
        }

        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
        {
            return new TosuUpdateInstallResult
            {
                Success = false,
                Message = "Không tìm thấy gói tosu-windows (.zip) trong bản phát hành mới nhất trên GitHub.",
            };
        }

        Directory.CreateDirectory(targetStagingDir);
        var tempZipPath = Path.Combine(targetStagingDir, $"tosu-update-{Guid.NewGuid():N}.zip");
        var tempExtractExe = Path.Combine(targetStagingDir, $"tosu-new-{Guid.NewGuid():N}.exe");

        try
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, info.DownloadUrl))
            using (var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
                await using var fs = new FileStream(tempZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
                await netStream.CopyToAsync(fs, ct);
            }

            // Validate ZIP magic header ("PK") before touching existing tosu.exe
            if (!HasZipMagicBytes(tempZipPath))
            {
                return new TosuUpdateInstallResult
                {
                    Success = false,
                    Message = "File tải về không phải gói ZIP hợp lệ từ GitHub.",
                };
            }

            using (var archive = ZipFile.OpenRead(tempZipPath))
            {
                var exeEntry = archive.Entries.FirstOrDefault(e =>
                    string.Equals(Path.GetFileName(e.FullName), "tosu.exe", StringComparison.OrdinalIgnoreCase));
                if (exeEntry is null)
                {
                    return new TosuUpdateInstallResult
                    {
                        Success = false,
                        Message = "Không tìm thấy file tosu.exe bên trong gói tải về.",
                    };
                }

                exeEntry.ExtractToFile(tempExtractExe, overwrite: true);
            }

            // Stop managed tosu cleanly so target tosu.exe can be atomically replaced
            stopRunningTosuAction();
            await Task.Delay(450, ct);

            var destExePath = Path.Combine(targetStagingDir, "tosu.exe");
            var replaced = false;
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    File.Move(tempExtractExe, destExePath, overwrite: true);
                    replaced = true;
                    break;
                }
                catch (IOException) when (attempt < 4)
                {
                    await Task.Delay(350, ct);
                }
            }

            if (!replaced)
            {
                return new TosuUpdateInstallResult
                {
                    Success = false,
                    Message = "tosu.exe đang bị khóa bởi tiến trình khác (hãy tắt cửa sổ tosu bên ngoài rồi thử lại).",
                };
            }

            if (!string.IsNullOrWhiteSpace(info.LatestVersion))
            {
                await File.WriteAllTextAsync(Path.Combine(targetStagingDir, "version.txt"), info.LatestVersion, ct);
            }

            return new TosuUpdateInstallResult
            {
                Success = true,
                InstalledVersion = info.LatestVersion,
                InstalledExePath = destExePath,
                Message = $"Đã cập nhật thành công tosu {info.LatestVersion}!",
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new TosuUpdateInstallResult
            {
                Success = false,
                Message = $"Lỗi khi cập nhật tosu: {ex.Message}",
            };
        }
        finally
        {
            TryDeleteFile(tempZipPath);
            TryDeleteFile(tempExtractExe);
        }
    }

    public static TosuReleaseInfo ParseGithubReleaseJson(JsonElement root, string currentVersion = "")
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);
        if (root.ValueKind != JsonValueKind.Object)
            return new TosuReleaseInfo { CurrentVersion = normalizedCurrent, Error = "Invalid GitHub API response." };

        var tag = root.TryGetProperty("tag_name", out var tagEl) && tagEl.ValueKind == JsonValueKind.String
            ? NormalizeVersion(tagEl.GetString() ?? string.Empty)
            : string.Empty;

        var htmlUrl = root.TryGetProperty("html_url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String
            ? (urlEl.GetString() ?? "https://github.com/tosuapp/tosu/releases/latest")
            : "https://github.com/tosuapp/tosu/releases/latest";

        var publishedAt = root.TryGetProperty("published_at", out var pubEl) && pubEl.ValueKind == JsonValueKind.String
            ? (pubEl.GetString() ?? string.Empty)
            : string.Empty;

        string downloadUrl = string.Empty;
        string assetName = string.Empty;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object) continue;
                var name = asset.TryGetProperty("name", out var nEl) && nEl.ValueKind == JsonValueKind.String
                    ? (nEl.GetString() ?? string.Empty)
                    : string.Empty;
                var dl = asset.TryGetProperty("browser_download_url", out var dlEl) && dlEl.ValueKind == JsonValueKind.String
                    ? (dlEl.GetString() ?? string.Empty)
                    : string.Empty;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl))
                    continue;

                var lower = name.ToLowerInvariant();
                if (lower.EndsWith(".zip") && lower.Contains("windows") && !lower.Contains("arm"))
                {
                    assetName = name;
                    downloadUrl = dl;
                    break;
                }
            }
        }

        var updateAvailable = !string.IsNullOrWhiteSpace(tag) &&
                              (string.IsNullOrWhiteSpace(normalizedCurrent) || IsNewerVersion(tag, normalizedCurrent));

        return new TosuReleaseInfo
        {
            CurrentVersion = normalizedCurrent,
            LatestVersion = tag,
            UpdateAvailable = updateAvailable,
            DownloadUrl = downloadUrl,
            AssetName = assetName,
            ReleasePageUrl = htmlUrl,
            PublishedAt = publishedAt,
        };
    }

    public static string NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;
        var trimmed = raw.Trim();
        return trimmed.StartsWith('v') || trimmed.StartsWith('V')
            ? "v" + trimmed[1..]
            : "v" + trimmed;
    }

    public static bool IsNewerVersion(string latest, string current)
    {
        var l = latest.TrimStart('v', 'V');
        var c = current.TrimStart('v', 'V');
        if (Version.TryParse(l, out var lv) && Version.TryParse(c, out var cv))
            return lv > cv;
        return !string.Equals(l, c, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasZipMagicBytes(string path)
    {
        try
        {
            Span<byte> header = stackalloc byte[4];
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return fs.Read(header) >= 2 && header[0] == (byte)'P' && header[1] == (byte)'K';
        }
        catch
        {
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore temp cleanup failure
        }
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
