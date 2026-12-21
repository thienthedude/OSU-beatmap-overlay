# OsuBeatOverlay

Overlay tải beatmap, xem Profile/Recent Plays và hiển thị **Live PP & Hit Counter HUD** an toàn cho **osu! (stable)**, lấy cảm hứng từ giao diện `osu.ppy.sh/beatmapsets` & `osu!lazer`. Chạy ngầm 1 lần dưới System Tray và tự động gắn vào cửa sổ `osu!.exe`.

## Tải bản chạy ngay (.exe) cho cộng đồng (Windows x64)
Tải bản phát hành mới nhất tại **[GitHub Releases (Latest)](https://github.com/thienthedude/OSU-beatmap-overlay/releases/latest)**:

| Gói tải về | Khuyến nghị cho | Yêu cầu |
|---|---|---|
| **`OsuBeatOverlay-v1.3.3-win-x64-Portable-AllInOne.zip`** *(Khuyên dùng)* | Giải nén là chạy ngay đầy đủ mọi tính năng (đã kèm sẵn `tosu v4.27.0` chạy ngầm cho Live PP HUD) | Không cần cài `.NET 8` (chỉ cần Windows 10/11 có sẵn WebView2) |
| **`OsuBeatOverlay-v1.3.3-win-x64-Portable-NoTosu.zip`** | Người đã cài sẵn `tosu`/`gosumemory` hoặc chỉ cần tải map + xem Profile | Không cần cài `.NET 8` |
| **`OsuBeatOverlay-v1.3.3-win-x64-Lightweight.zip`** (~0.6 MB) | Người đã cài sẵn `.NET 8 Desktop Runtime` muốn tải bản siêu nhẹ | Cần `.NET 8 Desktop Runtime` |

> **Cách chạy nhanh:** Giải nén `.zip` → mở `OsuBeatOverlay.exe` → mở `osu!` ở chế độ **Borderless** hoặc **Windowed** → nhấn `Alt + D` để mở overlay.

## Kiến trúc Anti-Cheat Safe (Zero-Touch)
- **Không inject DLL**, không hook DirectX/OpenGL vào `osu!.exe`.
- **Không `OpenProcess`**, không `ReadProcessMemory` / `WriteProcessMemory`, không `AttachThreadInput`, không giả lập phím/chuột (`SendInput`).
- Chỉ dùng Win32 Window API tiêu chuẩn (`SetWinEventHook(WINEVENT_OUTOFCONTEXT)`, `GetWindowRect`, `GetWindowText`, `RegisterHotKey`), đọc file bị động (`Songs/`, `osu!.<user>.cfg`, `scores.db`, `osu!.db`) và mở `.osz` tiêu chuẩn.
- Khi tích hợp `tosu` local cho Live PP HUD, app tự động ép `ENABLE_INGAME_OVERLAY=false` và `OPEN_DASHBOARD_ON_STARTUP=false` trong `tosu.env`.

## Tính năng chính
- **Tự gắn vào `osu! (stable)` & hỗ trợ cả Exclusive Fullscreen:** Bám khít tọa độ/kích thước cửa sổ osu! ở chế độ Borderless/Windowed bằng DWM Glass (`AllowsTransparency="False"` + `WindowChrome` giúp WebView2 tương tác 100% mượt mà), đồng thời tự chuyển đổi/khôi phục khi bấm phím tắt ở Exclusive Fullscreen.
- **Phím tắt toàn cục + Nút nổi thông minh:** Mặc định `Alt + D` (tùy chỉnh trong Cài đặt), kèm nút nổi nhỏ ở mép màn hình chỉ hiện khi ở menu và **tự động ẩn khi vào gameplay**.
- **Chế độ độc lập (Standalone):** Duyệt, nghe thử và tải trước map vào `Songs/` ngay cả khi chưa bật osu!.
- **Multi-Mirror API không cần đăng nhập:** Tự động chuyển đổi dự phòng giữa `osu.direct`, `Sayobot`, `BeatConnect`, `Nerinyan`, `Catboy (Mino)` và kiểm tra magic bytes ZIP (`.osz`) để tránh file lỗi/HTML.
- **Bộ lọc đầy đủ như `osu.ppy.sh/beatmapsets`:** Mode, Status, Sort, Star Rating, BPM, AR/CS/OD/HP, Length, Genre, Language, NSFW, ẩn map đã có.
- **Hiển thị Star Rating & Ước tính Tổng PP (4 chế độ):** Tính Star Rating và ước tính tổng PP (`SS` / `99%` / `98%` / `95%`) cho cả 4 chế độ `osu!`, `taiko`, `catch`, `mania` kèm giả lập mod (`NM/HD/HR/DT/EZ/HT`) ngay trên thẻ bài hát và cửa sổ chi tiết.
- **Profile & Beatmap vừa chơi:** Tự động nhận tên người chơi từ `osu!.<user>.cfg`, xem hồ sơ công khai `osu.ppy.sh` (không cần OAuth), biểu đồ Rank 90 ngày, lịch sử chơi 24h gần nhất, đọc điểm local từ `scores.db` + `osu!.db` (hỗ trợ định dạng `20250107+`) và theo dõi bài chơi trực tiếp trong phiên.
- **Gợi ý map thông minh (Tab `Gợi ý / For You`):** Tự phân tích Top Plays của bạn (khoảng Star Rating, BPM, mức PP, lọc riêng `4K`/`7K` cho Mania) và gợi ý map chưa có trong máy theo 3 chế độ **Farm PP**, **Đẩy kỹ năng (+0.5★)**, **Khởi động (-0.5★)** kèm **Tải hàng loạt (Batch Download)** 1 click.
- **Session Tracker (Phiên chơi hôm nay):** Theo dõi realtime ngay trên tab **Profile & Session**: biến động **+PP & Global Rank hôm nay**, thanh tiến độ mục tiêu PP trong ngày, thống kê & bộ lọc phân biệt rõ ràng **PASS / FAIL / QUIT / RETRY** (kèm % tiến độ bài), tổng thời gian chơi và **Best Play hôm nay**.
- **BXH Quốc gia theo từng bài hát (Tab `BXH Quốc gia` & trong Chi tiết Beatmap):** Tự động theo dõi bài hát bạn đang chọn trong `osu!` (hoặc tra bất kỳ link/ID beatmap nào), lọc bảng xếp hạng theo quốc gia (`VN` tự nhận, đổi được mọi nước), so sánh trực tiếp điểm của bạn (khớp trong Top 50 Global, đọc chính xác hạng Country từ `tosu` nếu có osu!supporter, hoặc so sánh kỷ lục máy từ `scores.db`) kèm số điểm cần thêm để vượt hạng kế tiếp.
- **Live HUD Pro (tích hợp `tosu` local chạy ngầm):**
  - Cửa sổ WPF xuyên chuột (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`), hiển thị realtime **Tên bài hát & Độ khó**, **Star Rating**, **4K/7K**, **Mods**, huy hiệu **Country Rank (`VN #X`)**, **Live PP / Tổng SS PP**, **FC PP**, **Accuracy / UR**, bộ đếm hit (`MAX / 300 / 200 / 100 / 50 / MISS + Ratio` cho `osu!mania`), **biểu đồ độ khó (Strain Graph có viền nổi + bộ đếm thời gian)** và **thanh lệch nhịp Early / Late (ms) nhận trực tiếp từ `/websocket/v2/precise` của `tosu`**.
  - Hỗ trợ **Mở khóa kéo thả vị trí HUD tự do**, **phím tắt ẩn/hiện nhanh HUD (`Alt + H`, 0ms không tắt `tosu`)**, đồng bộ đầy đủ Live HUD Pro sang cả widget **tosu In-Game Overlay**, tự chạy ẩn `tosu.exe` ngoài thư mục `OneDrive`/`Temp` và tự tắt khi đóng app.
- **Hỗ trợ phòng Multiplayer:** Tự phát hiện khi host phòng Multi chọn map bạn chưa có trong `Songs/` để hiện thông báo nổi 1-click **Tải & nạp ngay** (hoặc bật chế độ **Tự động tải luôn** trong Cài đặt).
- **Nghe thử nhạc nền, đồng bộ `Songs/` realtime, nạp `.osz` thông minh (chờ chơi xong map), tự bắt link Clipboard (Multiplayer), song ngữ VI / EN & chỉnh Accent Hue.**

## Lưu ý khi sử dụng (Borderless vs Exclusive Fullscreen)
- **Borderless / Windowed (Khuyên dùng — 100% Zero-Touch):** Cả Overlay tải map (`Alt + D`) lẫn **Live PP HUD** đều hiển thị trực tiếp đè lên `osu!` mà không inject bất kỳ DLL nào.
- **Exclusive Fullscreen:**
  - **Overlay tải map (`Alt + D`):** Tự chuyển ra tương tác mượt mà và tự trả `osu!` về Fullscreen khi đóng.
  - **Live PP HUD (2 lựa chọn trong Cài đặt → Live PP HUD):**
    1. **An toàn Zero-Touch (2 màn hình):** Chọn **Màn hình phụ** để ghim Live PP HUD sang màn hình thứ 2 khi `osu!` đang Exclusive Fullscreen ở màn hình chính.
    2. **Nâng cao cho 1 màn hình (Tùy chọn, mặc định TẮT):** Bật công tắc **tosu In-Game Overlay** trong Cài đặt (`ENABLE_INGAME_OVERLAY=true`), khởi động lại `osu!` rồi bấm `Ctrl + Shift + Space` → chuột phải → thêm **`OsuBeatOverlay Live PP HUD`** để vẽ thẳng lên Exclusive Fullscreen (lưu ý: `tosu` sẽ inject DLL overlay vào `osu!.exe`).
- Để dùng Live PP HUD tự chạy ngầm khi tự build từ mã nguồn, đặt `tosu.exe` (từ [tosu releases](https://github.com/tosuapp/tosu/releases)) vào `tools/tosu/tosu.exe` trước khi chạy `publish.ps1` hoặc chọn trực tiếp đường dẫn `tosu.exe` trong **Cài đặt → Live PP HUD**.

## Cách build & chạy
### 1. Chạy phát triển (Dev Mode với hot-reload)
```powershell
.\scripts\dev.ps1
```

### 2. Build & đóng gói bản chạy `.exe`
- Bản nhẹ (dùng `.NET 8 Desktop Runtime`, xuất ra `publish/lightweight/OsuBeatOverlay.exe`):
```powershell
.\scripts\publish.ps1
```
- Bản độc lập (không cần cài sẵn .NET, xuất ra `publish/self-contained/OsuBeatOverlay.exe`):
```powershell
.\scripts\publish.ps1 -SelfContained
```

- Đóng gói đầy đủ các gói `.zip` phát hành cho cộng đồng + `SHA256SUMS.txt`:
```powershell
.\scripts\package-release.ps1 -Version 1.3.3
```

### 3. Chạy kiểm thử tự động
```powershell
dotnet test src/OsuBeatOverlay.Tests/OsuBeatOverlay.Tests.csproj
```
