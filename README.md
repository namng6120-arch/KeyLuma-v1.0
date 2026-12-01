# KeyLuma

Ứng dụng desktop Windows (WPF + WinForms / .NET Framework 4.0 x64) điều khiển đèn RGB, keymap, macro và màn hình TFT cho các dòng bàn phím AULA (S75 Pro, F75, F75 Max, Nova 75, L99, F99 Pro...).

## Cấu trúc thư mục

```text
KeyLuma/
├── assets/          # Icon, Theme.xaml và Aurora.gif nhúng vào .exe
├── scripts/         # Build.ps1, MakeIcon.ps1, ProbeS75.ps1
├── src/
│   ├── Program.cs   # Điểm khởi chạy ứng dụng
│   ├── Core/        # Models, layout và dịch vụ bàn phím chung
│   ├── S75/         # Protocol, macro, animation và màn hình TFT cho S75 Pro
│   ├── UI/          # Cửa sổ WPF Studio và các trang chức năng
│   ├── Hub/         # HID native, driver và các engine xử lý (Audio, GIF, Games)
│   └── WIP/         # Các file tính năng mới đang phát triển (chưa nối vào build chính)
├── tools/           # Công cụ phụ trợ (BuildAurora.cs, Validate.cs cho QA)
└── docs/            # Log kiểm thử và ảnh chụp giao diện
```

## Cách build

Yêu cầu Windows có sẵn .NET Framework 4.0 (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).

```powershell
# Build bản phát hành (tạo dist\KeyLuma.exe)
powershell -ExecutionPolicy Bypass -File .\scripts\Build.ps1

# Build bản QA (kèm Validate.cs)
powershell -ExecutionPolicy Bypass -File .\scripts\Build.ps1 -Target dist\KeyLuma-QA.exe -Qa
```
