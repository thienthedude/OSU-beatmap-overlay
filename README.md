# OsuBeatOverlay

Overlay tải beatmap, xem Profile/Session/BXH Quốc gia và hiển thị **Live PP & Hit Counter HUD** an toàn (**100% Zero-Touch Anti-Cheat Safe**) cho cả **osu! (stable)** lẫn **osu!lazer**, lấy cảm hứng từ giao diện `osu.ppy.sh/beatmapsets` & `osu!lazer`. Chạy ngầm 1 lần dưới System Tray và tự động gắn vào cửa sổ `osu!.exe`.

## Tải bản chạy ngay (.exe) cho cộng đồng (Windows x64)
Tải bản phát hành mới nhất tại **[GitHub Releases (Latest)](https://github.com/thienthedude/OSU-beatmap-overlay/releases/latest)**. Hai phiên bản **Stable** và **Lazer** được đóng gói tách biệt hoàn toàn (bản Stable giữ nguyên kích thước siêu gọn, không gánh thư viện Realm; bản Lazer có sẵn bộ đọc `client.realm` & nạp IPC riêng biệt):

### 1. Bản dành cho `osu! (stable)` — `OsuBeatOverlay.exe`
| Gói tải về | Khuyến nghị cho | Yêu cầu |
|---|---|---|
| **`OsuBeatOverlay-v1.5.2-win-x64-Portable-AllInOne.zip`** *(Khuyên dùng)* | Giải nén là chạy ngay đầy đủ mọi tính năng (đã kèm sẵn `tosu` chạy ngầm cho Live PP HUD) | Không cần cài `.NET 8` (Windows 10/11 có sẵn WebView2) |
| **`OsuBeatOverlay-v1.5.2-win-x64-Portable-NoTosu.zip`** | Người đã cài sẵn `tosu`/`gosumemory` hoặc chỉ cần tải map + xem Profile | Không cần cài `.NET 8` |
| **`OsuBeatOverlay-v1.5.2-win-x64-Lightweight.zip`** (~0.6 MB) | Người đã cài sẵn `.NET 8 Desktop Runtime` muốn tải bản siêu nhẹ | Cần `.NET 8 Desktop Runtime` |

### 2. Bản dành cho `osu!lazer` — `OsuBeatOverlay-Lazer.exe`
| Gói tải về | Khuyến nghị cho | Yêu cầu |
|---|---|---|
| **`OsuBeatOverlay-Lazer-v1.5.2-win-x64-Portable-AllInOne.zip`** *(Khuyên dùng)* | Giải nén là chạy ngay trên `osu!lazer` (đọc `client.realm` read-only, nạp `.osz` qua Lazer IPC, kèm sẵn `tosu` + nút cập nhật 1-click) | Không cần cài `.NET 8` (Windows 10/11 có sẵn WebView2) |
| **`OsuBeatOverlay-Lazer-v1.5.2-win-x64-Portable-NoTosu.zip`** | Người chơi `osu!lazer` đã cài sẵn `tosu` hoặc chỉ cần tải map + Profile + BXH Quốc gia | Không cần cài `.NET 8` |
| **`OsuBeatOverlay-Lazer-v1.5.2-win-x64-Lightweight.zip`** | Người đã cài sẵn `.NET 8 Desktop Runtime` muốn tải bản gọn nhẹ cho `osu!lazer` | Cần `.NET 8 Desktop Runtime` |

> **Cách chạy nhanh:** Giải nén `.zip` tương ứng với bản game bạn đang chơi → mở `OsuBeatOverlay.exe` (Stable) hoặc `OsuBeatOverlay-Lazer.exe` (Lazer) → mở game ở chế độ **Borderless** hoặc **Windowed** → nhấn `Alt + D` để mở overlay.

## Kiến trúc Anti-Cheat Safe (Zero-Touch)
- **Không inject DLL**, không hook DirectX/OpenGL/Veldrid, không cài custom ruleset/plugin vào `osu!.exe`.
- **Không `OpenProcess`**, không `ReadProcessMemory` / `WriteProcessMemory`, không `AttachThreadInput`, không giả lập phím/chuột (`SendInput`).
- Chỉ dùng Win32 Window API tiêu chuẩn (`SetWinEventHook(WINEVENT_OUTOFCONTEXT)`, `GetWindowRect`, `GetWindowText`, `GetClassName`, `RegisterHotKey`), phân biệt cửa sổ Stable (`WindowsForms10.*`) và Lazer (`SDL_app`) hoàn toàn qua metadata công khai của cửa sổ.
- Đọc dữ liệu bị động:
  - **Stable:** `Songs/`, `osu!.<user>.cfg`, `scores.db`, `osu!.db`.
  - **Lazer:** Tự tạo bản sao snapshot **Read-Only** của `client.realm` (`DynamicRealm` — không bao giờ khóa database của game, không lỗi khi Lazer nâng cấp schema), đọc `storage.ini` / `game.ini` / `framework.ini`, và nạp `.osz` qua IPC chuẩn (`osu!.exe "<file.osz>"`).
- Khi tích hợp `tosu` local cho Live PP HUD, app tự động ép `ENABLE_INGAME_OVERLAY=false` và `OPEN_DASHBOARD_ON_STARTUP=false` trong `tosu.env`.

## Tính năng chính
- **Khởi chạy thông minh theo `osu!` (Không cần bật sẵn ở Windows Startup):**
  - Mở app **1 lần duy nhất** vào **Cài đặt → Hệ thống** để chọn 1 trong 2 cách (hoặc dùng cả 2):
    1. **Shortcut Desktop "osu! (with OsuBeatOverlay)":** 0% RAM nền, không cần quyền Admin, bấm vào mở đồng thời `osu!` + Overlay và tự thoát khi đóng game.
    2. **Windows Task Scheduler (Event ID 4688):** Xác nhận Admin 1 lần duy nhất — từ sau bấm icon `osu!` gốc ở bất kỳ đâu, Windows tự mở Overlay (~1s) và tự thoát sạch sau khi đóng `osu!`.
  - Hỗ trợ tùy chọn **Tự động thoát Overlay khi đóng `osu!`** (`AutoExitWithOsu`) và mặc định **chỉ bật `tosu.exe` khi `osu!` đang chạy** (`OnlyRunTosuWithOsu`) để tiết kiệm RAM tối đa.
- **Hai phiên bản độc lập cho `osu! stable` và `osu!lazer`:**
  - Tách riêng thư mục cấu hình (`%APPDATA%\OsuBeatOverlay` vs `%APPDATA%\OsuBeatOverlay-Lazer`), WebView2 cache, Single-Instance Mutex và Windows Startup — chạy song song cả 2 bản trên cùng 1 máy không xung đột.
  - Bản `osu!lazer` tự động nhận dữ liệu trong `%APPDATA%\osu` (kể cả khi đã di chuyển sang ổ khác qua `storage.ini`), tự nhận `osu!.exe` trong `%LOCALAPPDATA%\osulazer\current`, mặc định hiển thị BXH Quốc gia theo hệ tính điểm **Lazer**, và dùng telemetry gameplay từ `tosu` để hoãn nạp `.osz` khi đang chơi.
- **Tự động cập nhật `tosu.exe` 1-click từ GitHub (cho cả Stable & Lazer):**
  - Nút **Kiểm tra & Cập nhật tosu** ngay trong **Cài đặt → Live PP HUD** kết nối trực tiếp tới GitHub Releases (`tosuapp/tosu`), kiểm tra phiên bản mới, tải và thay thế an toàn khi `osu!lazer` cập nhật làm thay đổi memory offsets.
- **Tự gắn vào cửa sổ `osu!` & hỗ trợ cả Exclusive Fullscreen:** Bám khít tọa độ/kích thước cửa sổ osu! ở chế độ Borderless/Windowed bằng DWM Glass (`AllowsTransparency="False"` + `WindowChrome` giúp WebView2 tương tác 100% mượt mà), đồng thời tự chuyển đổi/khôi phục khi bấm phím tắt ở Exclusive Fullscreen.
- **Phím tắt toàn cục + Nút nổi thông minh:** Mặc định `Alt + D` (tùy chỉnh trong Cài đặt), kèm nút nổi nhỏ ở mép màn hình chỉ hiện khi ở menu và **tự động ẩn khi vào gameplay**.
- **Chế độ độc lập (Standalone):** Duyệt, nghe thử và tải trước map ngay cả khi chưa bật osu!.
- **Multi-Mirror API không cần đăng nhập:** Tự động chuyển đổi dự phòng giữa `osu.direct`, `Sayobot`, `BeatConnect`, `Nerinyan`, `Catboy (Mino)` và kiểm tra magic bytes ZIP (`.osz`) để tránh file lỗi/HTML.
- **Bộ lọc đầy đủ như `osu.ppy.sh/beatmapsets`:** Mode, Status, Sort, Star Rating, BPM, AR/CS/OD/HP, Length, Genre, Language, NSFW, ẩn map đã có.
- **Hiển thị Star Rating & Ước tính Tổng PP (4 chế độ):** Tính Star Rating và ước tính tổng PP (`SS` / `99%` / `98%` / `95%`) cho cả 4 chế độ `osu!`, `taiko`, `catch`, `mania` kèm giả lập mod (`NM/HD/HR/DT/EZ/HT`) ngay trên thẻ bài hát và cửa sổ chi tiết.
- **Profile & Session Tracker (Phiên chơi hôm nay):** Tự động nhận tên người chơi (`osu!.<user>.cfg` ở Stable / `game.ini` ở Lazer), xem hồ sơ công khai `osu.ppy.sh`, biểu đồ Rank 90 ngày, lịch sử chơi local (`scores.db` hoặc `client.realm`), biến động **+PP & Global Rank hôm nay**, thanh tiến độ mục tiêu PP, thống kê & bộ lọc phân biệt rõ ràng **PASS / FAIL / QUIT / RETRY** (kèm % tiến độ bài) và **Best Play hôm nay**.
- **Gợi ý map thông minh (Tab `Gợi ý / For You`):** Tự phân tích Top Plays của bạn (khoảng Star Rating, BPM, mức PP, lọc riêng `4K`/`7K` cho Mania) và gợi ý map chưa có trong máy theo 3 chế độ **Farm PP**, **Đẩy kỹ năng (+0.5★)**, **Khởi động (-0.5★)** kèm **Tải hàng loạt (Batch Download)** 1 click.
- **BXH Quốc gia theo từng bài hát (Tab `BXH Quốc gia` & trong Chi tiết Beatmap):** Tự động theo dõi bài hát đang chọn (hoặc tra link/ID beatmap bất kỳ), lọc theo quốc gia (`VN` tự nhận), so sánh điểm của bạn (khớp Top 50 Global, đọc hạng Country từ `tosu`, hoặc so sánh kỷ lục máy từ `scores.db` / `client.realm`) và hỗ trợ chuyển đổi **Điểm Lazer / Điểm Classic**.
- **Live HUD Pro (tích hợp `tosu` local chạy ngầm):**
  - Cửa sổ WPF xuyên chuột (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`), hiển thị realtime **Tên bài hát & Độ khó**, **Star Rating**, **4K/7K**, **Mods**, huy hiệu **Country Rank (`VN #X`)**, **Live PP / Tổng SS PP**, **FC PP**, **Accuracy / UR**, bộ đếm hit (`MAX / 300 / 200 / 100 / 50 / MISS + Ratio` cho `osu!mania`), **biểu đồ độ khó (Strain Graph + bộ đếm thời gian)** và **thanh lệch nhịp Early / Late (ms) nhận trực tiếp từ `/websocket/v2/precise` của `tosu`**.
  - Hỗ trợ **Mở khóa kéo thả vị trí HUD tự do**, **phím tắt ẩn/hiện nhanh HUD (`Alt + H`, 0ms không tắt `tosu`)**, đồng bộ sang widget **tosu In-Game Overlay**, tự chạy ẩn `tosu.exe` ngoài thư mục `OneDrive`/`Temp` và tự tắt khi đóng app.
- **Hỗ trợ phòng Multiplayer, nghe thử nhạc nền, tự bắt link Clipboard, song ngữ VI / EN & chỉnh Accent Hue.**

## Lưu ý khi sử dụng (Borderless vs Exclusive Fullscreen)
- **Borderless / Windowed (Khuyên dùng — 100% Zero-Touch):** Cả Overlay tải map (`Alt + D`) lẫn **Live PP HUD** đều hiển thị trực tiếp đè lên `osu!` mà không inject bất kỳ DLL nào.
- **Exclusive Fullscreen:**
  - **Overlay tải map (`Alt + D`):** Tự chuyển ra tương tác mượt mà và tự trả `osu!` về Fullscreen khi đóng.
  - **Live PP HUD (2 lựa chọn trong Cài đặt → Live PP HUD):**
    1. **An toàn Zero-Touch (2 màn hình):** Chọn **Màn hình phụ** để ghim Live PP HUD sang màn hình thứ 2 khi `osu!` đang Exclusive Fullscreen ở màn hình chính.
    2. **Nâng cao cho 1 màn hình (Tùy chọn, mặc định TẮT):** Bật công tắc **tosu In-Game Overlay** trong Cài đặt (`ENABLE_INGAME_OVERLAY=true`), khởi động lại `osu!` rồi bấm `Ctrl + Shift + Space` → chuột phải → thêm **`OsuBeatOverlay Live PP HUD`** để vẽ thẳng lên Exclusive Fullscreen (lưu ý: `tosu` sẽ inject DLL overlay vào `osu!.exe`).

## Cách build & chạy từ mã nguồn
### 1. Chạy phát triển (Dev Mode với hot-reload)
```powershell
.\scripts\dev.ps1
```

### 2. Build & xuất bản chạy `.exe`
- **osu! stable:**
```powershell
.\scripts\publish.ps1                  # Lightweight -> publish/lightweight/OsuBeatOverlay.exe
.\scripts\publish.ps1 -SelfContained   # Self-Contained -> publish/self-contained/OsuBeatOverlay.exe
```
- **osu!lazer:**
```powershell
.\scripts\publish.ps1 -Lazer                  # Lightweight -> publish/lazer-lightweight/OsuBeatOverlay-Lazer.exe
.\scripts\publish.ps1 -Lazer -SelfContained   # Self-Contained -> publish/lazer-self-contained/OsuBeatOverlay-Lazer.exe
```
- **Đóng gói đầy đủ 6 gói `.zip` phát hành cho cộng đồng (Stable + Lazer) + `SHA256SUMS.txt`:**
```powershell
.\scripts\package-release.ps1 -Version 1.5.2
```

### 3. Chạy kiểm thử tự động (Stable Core + Lazer Realm)
```powershell
dotnet test src/OsuBeatOverlay.Tests/OsuBeatOverlay.Tests.csproj
dotnet test src/OsuBeatOverlay.Lazer.Tests/OsuBeatOverlay.Lazer.Tests.csproj
```
