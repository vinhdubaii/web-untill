# web-untill

Desktop thu nhỏ kiểu macOS cho web app, viết bằng WinUI 3 và WebView2.

## Cài và chạy

1. Tải `web-untill-YY.MM.N-x64.zip` ở mục Releases.
2. Giải nén vào một thư mục cố định rồi chạy `web-untill.exe`.

Cần Windows 10 1809 trở lên và WebView2 Runtime (Windows 11 có sẵn).
File chưa ký số nên SmartScreen có thể cảnh báo ở lần mở đầu.

## Cách dùng

| Việc | Cách làm |
|---|---|
| Hiện Dock | Rê chuột xuống mép dưới |
| Thêm web | Nút **+** trên Dock |
| Sửa, xóa, đổi vị trí web | Chuột phải vào biểu tượng |
| Đóng / thu nhỏ / phóng to | Ba nút đỏ, vàng, xanh |
| Đổi nhóm (Stage Manager) | Bấm thumbnail bên trái |
| Gộp nhóm | Chuột phải vào thumbnail |
| Tách cửa sổ khỏi nhóm | Chuột phải vào thanh tiêu đề |
| Cài đặt, thoát | Nút bánh răng trên Dock |

Phím tắt: `F11` toàn màn hình · `Ctrl+Alt+D` Dock · `Ctrl+Alt+S` Stage Manager ·
`Ctrl+Alt+M` thu nhỏ · `Ctrl+Alt+W` đóng · `Ctrl+Alt+Q` thoát.

**Hiệu ứng:** Dock phóng to theo chuột, Magic Lamp khi thu nhỏ, Wobbly bản nhẹ khi kéo cửa sổ.
Tắt từng cái trong Cài đặt.

**Icon:** lấy icon lớn do trang web khai báo; nếu không có thì hỏi Google Favicon (Google sẽ
biết tên miền đó), cuối cùng là favicon của tab. Có thể tự chọn ảnh trong mục **Sửa…**.

**Tự khởi động:** bật trong Cài đặt. App chạy sau khi bạn đăng nhập Windows.

**Hình nền:** thêm thư mục trong Cài đặt, hoặc chép ảnh vào `Pictures\web-untill`.
Không có ảnh nào thì dùng hình nền có sẵn của Windows.

Dữ liệu (danh sách web, đăng nhập, log) nằm ở `%LOCALAPPDATA%\web-untill`.

## Phát hành

Mỗi lần push lên `main`, GitHub Actions build và tạo Release theo `năm.tháng.lần build`,
ví dụ `26.04.3`. Thêm `[skip ci]` vào commit để bỏ qua. Push chỉ sửa file `.md` không tạo Release.
Pull request chỉ build thử, không phát hành.
