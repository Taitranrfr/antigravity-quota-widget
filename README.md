# Antigravity Quota Widget (Windows 11 · C# / .NET 8)

Thanh mini widget gọn nhẹ ghim sát **Taskbar Windows 11**, giúp theo dõi trực tiếp **quota Antigravity đã dùng & còn lại** (khung 5 giờ và khung Tuần cho các nhóm model Gemini, Claude/GPT...) cùng thời gian đếm ngược reset.

## Tính năng chính
- **Thanh mini nổi kiểu Windows 11 (Dark / Light):** Luôn hiển thị gọn sát góc phải phía trên Taskbar, ẩn khỏi `Alt+Tab` và thanh ứng dụng Taskbar.
- **Hiển thị song song 2 khung quota chính (`5h` & `Tuần`):** Kèm thanh tiến trình đổi màu theo trạng thái (Xanh `>= 40%`, Vàng `15–39%`, Đỏ `< 15%`), có thể chọn hiện **% Còn lại** hoặc **% Đã dùng**.
- **Popup chi tiết kiểu Windows 11 Flyout:** Bấm vào thanh mini để mở bảng chi tiết từng nhóm model (**Đã dùng % · Còn lại %**, đếm ngược reset, giờ reset theo giờ máy, AI Credits).
- **Biểu tượng System Tray thông minh:** Hiện trực tiếp số `%` trên khay hệ thống, gửi thông báo cảnh báo khi quota sắp cạn.
- **Kéo thả tự do / Ghim lại góc phải (double-click):** Tự lưu vị trí, tùy chọn khóa vị trí, chỉnh độ đậm, chu kỳ cập nhật và **Khởi động cùng Windows**.
- **Chế độ Demo:** Có thể bật chế độ Demo ngay trong menu chuột phải hoặc popup để xem thử giao diện trước khi cài `agy` CLI.

## Yêu cầu trước khi chạy dữ liệu thật
1. Máy Windows 11 cài **Antigravity CLI (`agy`)** (v1.5.22 trở lên) và đã đăng nhập cùng tài khoản Google bằng lệnh:
   ```powershell
   agy
   ```
2. Kiểm tra lệnh lấy quota hoạt động bình thường:
   ```powershell
   agy usage --json
   ```
   *(Widget chỉ gọi trực tiếp lệnh `agy usage --json` chính thức của Antigravity CLI, không đọc cookie/token và không gửi dữ liệu ra máy chủ ngoài.)*

## Cách build trên Windows 11
Yêu cầu cài [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```powershell
# Chạy thử trực tiếp
dotnet run --project src\AntigravityQuota.Widget

# Hoặc đóng gói thành 1 file .exe nhẹ (yêu cầu .NET 8 Desktop Runtime)
.\build.ps1

# Hoặc đóng gói thành 1 file .exe độc lập (chạy mọi máy Win 11 không cần cài .NET)
.\build.ps1 -SelfContained
```

## Cấu trúc mã nguồn
- `src/AntigravityQuota.Core` — Model dữ liệu, trình phân tích JSON (`AgyQuotaParser`), runner gọi `agy` CLI (`AgyCliRunner`), định dạng tiếng Việt và lưu cấu hình.
- `src/AntigravityQuota.Widget` — Ứng dụng WPF Windows 11 (`MainWindow`, `DetailPopupWindow`, `SettingsWindow`, `TrayIconManager`, `StartupManager`, `Win32Interop`).
- `tests/AntigravityQuota.Tests` — Unit test xUnit kiểm tra parser, formatter, settings và fallback CLI.
