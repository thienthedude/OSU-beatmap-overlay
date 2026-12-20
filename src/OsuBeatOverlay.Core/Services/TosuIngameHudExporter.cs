using System.Text;
using System.Text.Json;
using OsuBeatOverlay.Core.Models;

namespace OsuBeatOverlay.Core.Services;

/// <summary>
/// Exports a matching self-contained HTML Live PP HUD widget into tosu's static/ folder
/// (static/OsuBeatOverlayHUD/) so users who opt in to tosu's In-Game Overlay can display
/// the exact OsuBeatOverlay Live PP HUD directly inside osu! Exclusive Fullscreen.
/// </summary>
public static class TosuIngameHudExporter
{
    public const string FolderName = "OsuBeatOverlayHUD";

    private const string MetadataText = """
        Usecase: ingame, obs
        Name: OsuBeatOverlay Live PP HUD
        Version: 1.2.0
        Author: OsuBeatOverlay
        CompatibleWith: tosu
        Resolution: 480x165
        """;

    public static string EnsureIngameHudAssets(string tosuExePath, AppSettings? settings)
    {
        var tosuDir = Path.GetDirectoryName(tosuExePath);
        if (string.IsNullOrWhiteSpace(tosuDir) || !Directory.Exists(tosuDir))
            return string.Empty;

        var counterDir = Path.Combine(tosuDir, "static", FolderName);
        Directory.CreateDirectory(counterDir);

        try
        {
            var metaPath = Path.Combine(counterDir, "metadata.txt");
            File.WriteAllText(metaPath, MetadataText.Trim() + Environment.NewLine, new UTF8Encoding(false));

            var htmlPath = Path.Combine(counterDir, "index.html");
            File.WriteAllText(htmlPath, BuildIndexHtml(), new UTF8Encoding(false));

            WriteHudConfig(counterDir, settings ?? new AppSettings());
        }
        catch
        {
            // Never crash host if static folder is temporarily locked
        }

        return counterDir;
    }

    public static void WriteHudConfig(string counterDir, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(counterDir) || !Directory.Exists(counterDir))
            return;

        var cfg = new
        {
            accentHue = settings.AccentHue,
            showPp = settings.LiveHudShowPp,
            showHits = settings.LiveHudShowHits,
            showStrainGraph = settings.LiveHudShowStrainGraph,
            showHitError = settings.LiveHudShowHitError,
            showInMenu = settings.LiveHudShowInMenu,
            opacity = Math.Clamp(settings.LiveHudOpacity, 0.35, 1.0),
        };

        var json = JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(counterDir, "hud-config.json"), json, new UTF8Encoding(false));
    }

    private static string BuildIndexHtml() => """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1" />
          <title>OsuBeatOverlay Live PP HUD</title>
          <style>
            :root {
              --hue: 333;
              --accent: hsl(var(--hue), 85%, 64%);
              --accent-border: hsla(var(--hue), 85%, 64%, 0.55);
              --accent-dim: hsla(var(--hue), 85%, 64%, 0.16);
              --hud-opacity: 0.92;
            }
            * { box-sizing: border-box; margin: 0; padding: 0; }
            html, body {
              width: 100%;
              height: 100%;
              background: transparent;
              overflow: hidden;
              font-family: "Segoe UI", system-ui, -apple-system, sans-serif;
              user-select: none;
              -webkit-font-smoothing: antialiased;
            }
            .wrap {
              display: inline-flex;
              padding: 4px;
              opacity: 0;
              transform: translateY(3px);
              transition: opacity 180ms ease, transform 180ms ease;
            }
            .wrap.visible {
              opacity: var(--hud-opacity);
              transform: translateY(0);
            }
            .card {
              background: rgba(19, 14, 20, 0.90);
              border: 1.2px solid var(--accent-border);
              border-radius: 12px;
              box-shadow: 0 8px 24px rgba(0, 0, 0, 0.52), inset 0 0 0 1px rgba(255, 255, 255, 0.08);
              padding: 8px 13px;
              color: #ffffff;
              display: flex;
              flex-direction: column;
              gap: 5px;
              font-variant-numeric: tabular-nums;
            }
            .meta {
              display: flex;
              align-items: center;
              justify-content: space-between;
              gap: 10px;
            }
            .meta.hidden { display: none; }
            .badges {
              display: flex;
              align-items: center;
              gap: 5px;
            }
            .badge {
              display: inline-flex;
              align-items: center;
              border-radius: 5px;
              padding: 1px 6px;
              font-size: 10px;
              font-weight: 800;
              letter-spacing: 0.01em;
              border: 1px solid rgba(255, 255, 255, 0.22);
            }
            .badge.hidden { display: none; }
            .badge-key {
              background: rgba(102, 232, 255, 0.16);
              border-color: rgba(102, 232, 255, 0.42);
              color: #8ceeff;
              font-size: 9.5px;
            }
            .badge-mods {
              background: rgba(255, 102, 171, 0.18);
              border-color: rgba(255, 102, 171, 0.45);
              color: #ff98c8;
              font-size: 9.5px;
            }
            .accur {
              color: rgba(228, 213, 223, 0.78);
              font-size: 10px;
              font-weight: 700;
              white-space: nowrap;
            }
            .main {
              display: flex;
              align-items: center;
            }
            .pp-block {
              min-width: 108px;
              margin-right: 13px;
            }
            .pp-block.no-margin { margin-right: 0; }
            .pp-block.hidden { display: none; }
            .pp-row {
              display: flex;
              align-items: baseline;
              line-height: 1;
            }
            .pp-val {
              font-size: 22px;
              font-weight: 800;
              color: #ffffff;
            }
            .pp-unit {
              font-size: 11.5px;
              font-weight: 700;
              color: var(--accent);
              margin-left: 2px;
            }
            .pp-ss-inline {
              font-size: 11px;
              font-weight: 600;
              color: rgba(224, 207, 216, 0.56);
              margin-left: 3px;
            }
            .pp-ss-inline.hidden { display: none; }
            .bar-track {
              height: 3px;
              width: 106px;
              background: rgba(255, 255, 255, 0.15);
              border-radius: 2px;
              margin: 4px 0;
              overflow: hidden;
            }
            .bar-fill {
              height: 100%;
              width: 0%;
              background: var(--accent);
              border-radius: 2px;
              transition: width 120ms linear;
            }
            .pp-sub {
              display: flex;
              align-items: center;
              min-height: 14px;
            }
            .fc-pill {
              display: inline-block;
              background: var(--accent-dim);
              color: #ff9ace;
              border-radius: 4px;
              padding: 1px 5px;
              font-size: 9.5px;
              font-weight: 700;
            }
            .fc-pill.hidden { display: none; }
            .ss-sub {
              font-size: 10px;
              font-weight: 600;
              color: rgba(224, 207, 216, 0.68);
            }
            .ss-sub.hidden { display: none; }
            .divider {
              width: 1px;
              height: 36px;
              background: rgba(255, 255, 255, 0.18);
              margin-right: 12px;
            }
            .divider.hidden { display: none; }
            .hits-block {
              display: flex;
              flex-direction: column;
              align-items: flex-end;
            }
            .hits-block.hidden { display: none; }
            .hits-row {
              display: flex;
              align-items: center;
              gap: 6px;
            }
            .hit-col {
              min-width: 30px;
              display: flex;
              flex-direction: column;
              align-items: center;
            }
            .hit-col.wide { min-width: 36px; }
            .hit-col.hidden { display: none; }
            .hit-lbl {
              font-size: 8.5px;
              font-weight: 800;
              letter-spacing: 0.03em;
            }
            .hit-num {
              font-size: 14px;
              font-weight: 700;
              color: #ffffff;
            }
            .hit-num.miss { color: #ff8a9e; font-weight: 800; }
            .hit-num.sb { color: #fdba74; }
            .ratio {
              margin-top: 2px;
              font-size: 9.5px;
              font-weight: 600;
              color: rgba(216, 200, 212, 0.74);
            }
            .ratio.hidden { display: none; }
          </style>
        </head>
        <body>
          <div id="wrap" class="wrap">
            <div class="card">
              <div id="meta" class="meta hidden">
                <div class="badges">
                  <span id="starBadge" class="badge hidden">★ 0.00</span>
                  <span id="keyBadge" class="badge badge-key hidden">4K</span>
                  <span id="modsBadge" class="badge badge-mods hidden">+DT</span>
                </div>
                <span id="accUr" class="accur"></span>
              </div>
              <div class="main">
                <div id="ppBlock" class="pp-block">
                  <div class="pp-row">
                    <span id="ppVal" class="pp-val">0</span>
                    <span class="pp-unit">pp</span>
                    <span id="ssInline" class="pp-ss-inline hidden"> / 0</span>
                  </div>
                  <div class="bar-track"><div id="barFill" class="bar-fill"></div></div>
                  <div class="pp-sub">
                    <span id="fcPill" class="fc-pill hidden">FC 0pp</span>
                    <span id="ssSub" class="ss-sub">SS 0 pp</span>
                  </div>
                </div>
                <div id="divider" class="divider"></div>
                <div id="hitsBlock" class="hits-block">
                  <div class="hits-row">
                    <div id="colGeki" class="hit-col wide hidden">
                      <span class="hit-lbl" style="color:#7ce8ff">MAX</span>
                      <span id="valGeki" class="hit-num">0</span>
                    </div>
                    <div id="colGreat" class="hit-col wide">
                      <span id="lblGreat" class="hit-lbl" style="color:#60d5ff">300</span>
                      <span id="valGreat" class="hit-num">0</span>
                    </div>
                    <div id="colKatu" class="hit-col hidden">
                      <span class="hit-lbl" style="color:#38bdf8">200</span>
                      <span id="valKatu" class="hit-num">0</span>
                    </div>
                    <div id="colOk" class="hit-col">
                      <span id="lblOk" class="hit-lbl" style="color:#4ade80">100</span>
                      <span id="valOk" class="hit-num">0</span>
                    </div>
                    <div id="colMeh" class="hit-col">
                      <span id="lblMeh" class="hit-lbl" style="color:#fbbf24">50</span>
                      <span id="valMeh" class="hit-num">0</span>
                    </div>
                    <div id="colMiss" class="hit-col">
                      <span class="hit-lbl" style="color:#fb7185">MISS</span>
                      <span id="valMiss" class="hit-num miss">0</span>
                    </div>
                    <div id="colSb" class="hit-col hidden">
                      <span class="hit-lbl" style="color:#fb923c">SB</span>
                      <span id="valSb" class="hit-num sb">0</span>
                    </div>
                  </div>
                  <div id="ratio" class="ratio hidden"></div>
                </div>
              </div>
            </div>
          </div>

          <script>
            const $ = (id) => document.getElementById(id);
            let cfg = { accentHue: 333, showPp: true, showHits: true, showInMenu: false, opacity: 0.92 };
            let latestData = null;

            function applyConfig() {
              document.documentElement.style.setProperty('--hue', String(cfg.accentHue ?? 333));
              document.documentElement.style.setProperty('--hud-opacity', String(Math.max(0.35, Math.min(1, cfg.opacity ?? 0.92))));
              if (latestData) render(latestData);
            }

            async function pollConfig() {
              try {
                const res = await fetch('./hud-config.json?t=' + Date.now(), { cache: 'no-store' });
                if (res.ok) {
                  const next = await res.json();
                  cfg = { ...cfg, ...next };
                  applyConfig();
                }
              } catch {}
            }
            pollConfig();
            setInterval(pollConfig, 3000);

            function starStyle(sr) {
              if (sr < 2.0) return { bg: '#4fc0ff', fg: '#160e14', gold: false };
              if (sr < 2.7) return { bg: '#4fffd5', fg: '#160e14', gold: false };
              if (sr < 4.0) return { bg: '#7cff4f', fg: '#160e14', gold: false };
              if (sr < 5.0) return { bg: '#f6f05c', fg: '#160e14', gold: false };
              if (sr < 6.0) return { bg: '#ff66aa', fg: '#160e14', gold: false };
              if (sr < 7.0) return { bg: '#7e57eb', fg: '#ffffff', gold: false };
              if (sr < 8.0) return { bg: '#2b227a', fg: '#ffd966', gold: true };
              return { bg: '#161620', fg: '#ffd966', gold: true };
            }

            function render(d) {
              latestData = d;
              const stateNum = Number(d?.state?.number ?? 0);
              const isPlayingOrResults = stateNum === 2 || stateNum === 7;
              const anySection = cfg.showPp || cfg.showHits;
              const shouldShow = anySection && (isPlayingOrResults || cfg.showInMenu);

              $('wrap').classList.toggle('visible', shouldShow);
              if (!shouldShow) return;

              const rs = d?.resultsScreen;
              const hasResults = stateNum === 7 && rs && (Number(rs.score || 0) > 0 || Number(rs.accuracy || 0) > 0 || Number(rs?.pp?.current || 0) > 0);
              const scoreSrc = hasResults ? rs : (d?.play || {});

              let mode = 0;
              if (stateNum === 2 || hasResults) {
                mode = Number(scoreSrc?.mode?.number ?? d?.play?.mode?.number ?? d?.settings?.mode?.number ?? d?.beatmap?.mode?.number ?? 0);
              } else {
                mode = Number(d?.settings?.mode?.number ?? d?.beatmap?.mode?.number ?? 0);
              }

              const liveStars = Number(d?.beatmap?.stats?.stars?.live ?? 0);
              const totalStars = Number(d?.beatmap?.stats?.stars?.total ?? 0);
              const stars = isPlayingOrResults ? (liveStars > 0 ? liveStars : totalStars) : totalStars;

              if (stars > 0) {
                const st = starStyle(stars);
                $('starBadge').textContent = '★ ' + stars.toFixed(2);
                $('starBadge').style.background = st.bg;
                $('starBadge').style.color = st.fg;
                $('starBadge').style.borderColor = st.gold ? 'rgba(255,217,102,0.6)' : 'rgba(255,255,255,0.22)';
                $('starBadge').classList.remove('hidden');
              } else {
                $('starBadge').classList.add('hidden');
              }

              const cs = Math.round(Number(d?.beatmap?.stats?.cs?.converted ?? d?.beatmap?.stats?.cs?.original ?? 0));
              if (mode === 3 && cs >= 1 && cs <= 18) {
                $('keyBadge').textContent = cs + 'K';
                $('keyBadge').classList.remove('hidden');
              } else {
                $('keyBadge').classList.add('hidden');
              }

              let mods = String(scoreSrc?.mods?.name ?? d?.play?.mods?.name ?? '').trim();
              if (mods.toUpperCase() === 'NM') mods = '';
              if (mods) {
                $('modsBadge').textContent = '+' + mods;
                $('modsBadge').classList.remove('hidden');
              } else {
                $('modsBadge').classList.add('hidden');
              }

              const acc = Number(scoreSrc?.accuracy ?? 0);
              const ur = Number(scoreSrc?.unstableRate ?? d?.play?.unstableRate ?? 0);
              $('accUr').textContent = isPlayingOrResults && acc > 0
                ? (ur > 0 ? `${acc.toFixed(2)}% · ${Math.round(ur)} UR` : `${acc.toFixed(2)}%`)
                : '';

              const metaVisible = !$('starBadge').classList.contains('hidden')
                || !$('keyBadge').classList.contains('hidden')
                || !$('modsBadge').classList.contains('hidden')
                || $('accUr').textContent.length > 0;
              $('meta').classList.toggle('hidden', !metaVisible);

              $('ppBlock').classList.toggle('hidden', !cfg.showPp);
              $('ppBlock').classList.toggle('no-margin', !cfg.showHits);
              $('hitsBlock').classList.toggle('hidden', !cfg.showHits);
              $('divider').classList.toggle('hidden', !(cfg.showPp && cfg.showHits));

              const currentPp = Number(scoreSrc?.pp?.current ?? 0);
              const fcPp = Number(scoreSrc?.pp?.fc ?? 0);
              const ssPp = Number(d?.performance?.accuracy?.['100'] ?? 0);
              const hits = scoreSrc?.hits || {};
              const geki = Number(hits.geki ?? hits['300g'] ?? 0);
              const c300 = Number(hits['300'] ?? 0);
              const katu = Number(hits.katu ?? hits['200'] ?? 0);
              const c100 = Number(hits['100'] ?? 0);
              const c50 = Number(hits['50'] ?? 0);
              const miss = Number(hits['0'] ?? hits.miss ?? 0);
              const sb = Number(hits.sliderBreaks ?? 0);

              if (cfg.showPp) {
                const displayPp = isPlayingOrResults ? currentPp : ssPp;
                $('ppVal').textContent = String(Math.round(displayPp));
                if (ssPp > 0) {
                  $('ssInline').textContent = ' / ' + Math.round(ssPp);
                  $('ssInline').classList.remove('hidden');
                  $('barFill').style.width = (Math.max(0, Math.min(1, displayPp / ssPp)) * 100).toFixed(1) + '%';
                } else {
                  $('ssInline').classList.add('hidden');
                  $('barFill').style.width = '0%';
                }

                const showFc = isPlayingOrResults && fcPp > 0 && (miss > 0 || sb > 0 || fcPp - currentPp >= 2);
                if (showFc) {
                  $('fcPill').textContent = 'FC ' + Math.round(fcPp) + 'pp';
                  $('fcPill').classList.remove('hidden');
                  $('ssSub').classList.add('hidden');
                } else {
                  $('fcPill').classList.add('hidden');
                  $('ssSub').classList.remove('hidden');
                  $('ssSub').textContent = ssPp > 0 ? ('SS ' + Math.round(ssPp) + ' pp') : (acc.toFixed(2) + '%');
                }
              }

              if (cfg.showHits) {
                const isMania = mode === 3;
                const isTaiko = mode === 1;
                $('colGeki').classList.toggle('hidden', !isMania);
                $('colKatu').classList.toggle('hidden', !isMania);
                $('colMeh').classList.toggle('hidden', isTaiko);
                $('colSb').classList.toggle('hidden', isMania || isTaiko || sb <= 0);
                $('valSb').textContent = String(sb);

                if (isMania) {
                  $('lblGreat').textContent = '300';
                  $('lblGreat').style.color = '#facc15';
                  $('lblOk').textContent = '100';
                  $('lblOk').style.color = '#4ade80';
                  $('lblMeh').style.color = '#a1a1aa';
                  $('valGeki').textContent = String(geki);
                  $('valGreat').textContent = String(c300);
                  $('valKatu').textContent = String(katu);
                  $('valOk').textContent = String(c100);
                  $('valMeh').textContent = String(c50);
                  $('valMiss').textContent = String(miss);
                  if (c300 > 0) {
                    $('ratio').textContent = 'Ratio ' + (geki / c300).toFixed(2) + ':1';
                    $('ratio').classList.remove('hidden');
                  } else if (geki > 0) {
                    $('ratio').textContent = 'Ratio ∞:1';
                    $('ratio').classList.remove('hidden');
                  } else {
                    $('ratio').classList.add('hidden');
                  }
                } else if (isTaiko) {
                  $('lblGreat').textContent = 'GREAT';
                  $('lblGreat').style.color = '#60d5ff';
                  $('lblOk').textContent = 'OK';
                  $('lblOk').style.color = '#4ade80';
                  $('valGreat').textContent = String(c300);
                  $('valOk').textContent = String(c100);
                  $('valMiss').textContent = String(miss);
                  $('ratio').classList.add('hidden');
                } else {
                  $('lblGreat').textContent = mode === 2 ? 'FRUIT' : '300';
                  $('lblGreat').style.color = '#60d5ff';
                  $('lblOk').textContent = mode === 2 ? 'DROP' : '100';
                  $('lblOk').style.color = '#4ade80';
                  $('lblMeh').style.color = '#fbbf24';
                  $('valGreat').textContent = String(c300);
                  $('valOk').textContent = String(c100);
                  $('valMeh').textContent = String(c50);
                  $('valMiss').textContent = String(miss);
                  $('ratio').classList.add('hidden');
                }
              }
            }

            function connectWs() {
              const proto = location.protocol === 'https:' ? 'wss:' : 'ws:';
              const host = location.host || '127.0.0.1:24050';
              const ws = new WebSocket(`${proto}//${host}/websocket/v2`);
              ws.onmessage = (ev) => {
                try {
                  const payload = JSON.parse(ev.data);
                  if (payload && payload.play) render(payload);
                } catch {}
              };
              ws.onclose = () => setTimeout(connectWs, 1500);
              ws.onerror = () => { try { ws.close(); } catch {} };
            }
            connectWs();
          </script>
        </body>
        </html>
        """;
}
