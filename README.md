# web-untill

Desktop thu nhỏ kiểu macOS cho web app, viết bằng WinUI 3 và WebView2.

## Cài và chạy

1. Tải `web-untill-YY.MM.N-setup.exe` ở mục Releases.
2. Chạy file cài đặt. Mặc định cài cho riêng bạn (không cần quyền admin); chọn "mọi người dùng" nếu muốn.

Cần Windows 10 1809 trở lên và WebView2 Runtime (Windows 11 có sẵn).
File chưa ký số nên SmartScreen có thể cảnh báo ở lần mở đầu.

**Cập nhật:** app tự hỏi khi có bản mới trên GitHub (tắt hoặc kiểm tra tay trong Cài đặt). Bấm **Cập nhật**
là app tải file cài đặt, đối chiếu mã SHA-256, đóng lại, cài đè lên bản cũ rồi tự mở lại.
Danh sách web, đăng nhập và cài đặt nằm ngoài thư mục cài nên được giữ nguyên.

**Đang dùng bản zip cũ?** Cài bằng file `-setup.exe`, sau đó xóa thư mục giải nén cũ.
Dữ liệu ở `%LOCALAPPDATA%\web-untill` vẫn dùng tiếp.

## Cách dùng

| Việc | Cách làm |
|---|---|
| Hiện Dock (khi đang tự ẩn) | Rê chuột xuống mép dưới |
| Mở Launchpad | Bấm biểu tượng Launchpad trên Dock, hoặc `Ctrl+Alt+L` |
| Thêm web | Chuột phải vào desktop → **Thêm web…** (web mới nằm trong Launchpad, chưa ghim) |
| Ghim / bỏ ghim web trên Dock | Chuột phải vào web trong Launchpad hoặc trên Dock |
| Sửa web | Chuột phải vào biểu tượng |
| Xóa web | Chuột phải vào web trong Launchpad |
| Đóng / thu nhỏ / phóng to | Ba nút đỏ, vàng, xanh |
| Đổi nhóm (Stage Manager) | Bấm thumbnail bên trái |
| Gộp nhóm | Chuột phải vào thumbnail |
| Tách cửa sổ khỏi nhóm | Chuột phải vào thanh tiêu đề |
| Cài đặt | Bấm ảnh đại diện ở góc trên bên trái → **Cài đặt…**, chuột phải vào desktop hoặc biểu tượng Launchpad, hoặc `Ctrl+Alt+,` |
| Đổi ảnh đại diện, tên | Cài đặt → **Hồ sơ** (ô trên cùng của thanh bên) → **Chọn ảnh…**, chọn ảnh từ bất kỳ thư mục nào |
| Thoát | Bấm ảnh đại diện → **Thoát**, hoặc `Ctrl+Alt+Q` |
| Bật / tắt Stage Manager | Chuột phải vào biểu tượng Launchpad, trong Cài đặt, hoặc `Ctrl+Alt+S` |
| Mở Finder | Bấm biểu tượng Finder (đầu Dock), hoặc `Ctrl+Alt+F` |
| Mission Control | `Ctrl+Alt+↑`, menu **View → Mission Control**, hoặc bấm chip `1/3` trên thanh trên cùng |
| Chuyển Desktop (Spaces) | `Ctrl+Alt+←` / `→`, `Ctrl+Alt+1…9`, hoặc bấm Desktop trong Mission Control |
| Chuyển cửa sổ sang Desktop khác | Kéo thẻ cửa sổ thả lên Desktop trong Mission Control, hoặc chuột phải thanh tiêu đề → **Chuyển sang Desktop** |

Phím tắt: `F11` toàn màn hình · `Ctrl+Alt+D` Dock luôn hiện / tự ẩn · `Ctrl+Alt+S` Stage Manager ·
`Ctrl+Alt+L` Launchpad · `Ctrl+Alt+F` Finder · `Ctrl+Alt+,` Cài đặt · `Ctrl+Alt+M` thu nhỏ · `Ctrl+Alt+W` đóng · `Ctrl+Alt+Q` thoát ·
`Ctrl+Alt+↑` Mission Control · `Ctrl+Alt+←/→` và `Ctrl+Alt+1…9` chuyển Desktop.

**Thanh trên cùng** (luôn hiện, không ẩn theo trang toàn màn hình), giống thanh menu của macOS:

- Bên trái: **ảnh đại diện** của bạn thay cho logo, bấm vào mở menu hệ thống (Giới thiệu, Cài đặt, Kiểm tra cập nhật, Đổi hình nền, Thoát), tên cửa sổ đang chọn và các menu
  **File / Edit / View**. Menu chỉ có những việc của một trình duyệt web: thêm web, cửa sổ mới, sao chép địa chỉ trang,
  mở bằng trình duyệt mặc định, hoàn tác / cắt / sao chép / dán / chọn tất cả (gửi phím vào trang), quay lại / tiến tới /
  tải lại, cùng các công tắc Stage Manager, Dock tự ẩn, toàn màn hình.
- Bên phải: số Desktop (khi có từ 2 Desktop), **âm lượng** (chỉnh được, tắt tiếng), **Wi-Fi** (bật / tắt, danh sách mạng xung quanh, bấm để kết nối và nhập mật khẩu ngay trong menu,
  ngắt kết nối, mở cài đặt mạng), **pin** (chỉ hiển thị, tự ẩn trên PC không có pin), trung tâm điều khiển và đồng hồ có lịch.

**Cài đặt** là một cửa sổ riêng như System Settings của macOS: thanh bên có ô tìm kiếm (gõ không dấu cũng được), hồ sơ của bạn
và các trang Chung, Desktop & Stage Manager, Dock, Hình nền, Hiệu ứng, Phím tắt, Giới thiệu. Không có nút Lưu: đổi gì là áp dụng ngay.
Khi đang mở, Cài đặt nằm trên Dock với icon `src/WebUntill/Assets/settings.png`. Ảnh đại diện được chép vào `%LOCALAPPDATA%\web-untill\avatar`,
nên xóa hay dời ảnh gốc cũng không mất.

Cài đặt và Finder được vẽ bằng **HTML** trong WebView2 (thư mục `src/WebUntill/Web`, copy cạnh file exe); C# lo phần việc thật
(đọc/ghi cài đặt, duyệt thư mục, sao chép, xóa vào Thùng rác). Trang HTML chỉ nói chuyện với C# qua `UI/PageBridge.cs`, chỉ nhận
tin từ chính trang của app, và không bao giờ gửi đường dẫn file: nó chỉ nói "mục số 3 và 5 của danh sách này".

**Desktop (Spaces):** mỗi Desktop có cửa sổ và nhóm Stage Manager riêng; chuyển Desktop có hiệu ứng trượt ngang.
Mission Control hiện các Desktop thành hàng hình nhỏ ở trên (bấm **+** để thêm, rê chuột vào để thấy nút xóa), cửa sổ của
Desktop đang mở trải bên dưới. Xóa một Desktop thì cửa sổ của nó chuyển sang Desktop bên cạnh. Số Desktop được nhớ lần sau;
cửa sổ thì không (như cách app vẫn mở lại từ đầu). Bấm biểu tượng một web đang mở ở Desktop khác sẽ nhảy sang Desktop đó.

**Dock** có ba kiểu hiện/ẩn như macOS (chọn trong Cài đặt):

1. **Luôn hiện** — Dock đứng yên ở mép dưới và chừa chỗ, cửa sổ phóng to không đè lên nó.
2. **Tự ẩn và hiện** (mặc định) — Dock ẩn hẳn để rộng chỗ; rê chuột xuống mép dưới thì trượt ra,
   rời đi thì thu lại. `Ctrl+Alt+D` đổi nhanh giữa kiểu 1 và 2.
3. **Ẩn khi trang web toàn màn hình** — kể cả ở kiểu *Luôn hiện*, Dock tự ẩn khi trang vào toàn màn hình
   (video, game…). Muốn gọi lại, đưa chuột xuống mép dưới và đẩy nhẹ xuống thêm một chút (giữ khoảng nửa giây).
   Tắt được trong Cài đặt.

Dock trượt ra/vào mượt, dãn ra hoặc thu lại khi thêm, xóa, đổi chỗ icon hay có cửa sổ thu nhỏ vào Dock;
cửa sổ phóng to cũng trượt theo khi Dock đổi kiểu.

**Hiệu ứng:** Dock phóng to theo chuột, Magic Lamp khi thu nhỏ, Wobbly bản nhẹ khi kéo cửa sổ.
Tắt từng cái trong Cài đặt.

**Finder:** cửa sổ duyệt file kiểu macOS, nằm đầu Dock (icon là file `src/WebUntill/Assets/finder.png`; chưa có file thì dùng hình thư mục).
Thanh bên có *Gần đây*, *Ứng dụng* (các web trong Launchpad), Desktop, Tài liệu, Tải về, OneDrive, Google Drive, các ổ đĩa và Thùng rác.
Xem dạng biểu tượng hoặc danh sách (`Ctrl+1` / `Ctrl+2`), bấm tiêu đề cột để sắp xếp, gõ vào ô *Tìm kiếm* để lọc trong thư mục đang mở,
kéo chuột ra vùng trống để chọn nhiều mục, gõ vài chữ đầu của tên để nhảy tới mục đó.
Ảnh, video, PDF, Office… có ảnh xem trước do Windows tạo; file đám mây chưa tải về (OneDrive, Google Drive) hiện mờ kèm biểu tượng
đám mây và không bị tải về chỉ vì được liệt kê. Bấm đúp một file `.gdoc`, `.gsheet`, `.gslides` thì mở tài liệu Google trong một cửa sổ web.
Ảnh, video, âm thanh, PDF và văn bản/code (`.txt`, `.md`, `.json`, `.cs`, `.html`…) mở ngay trong một cửa sổ xem của web-untill, không mở ứng dụng ngoài
(file `.html` chỉ hiện mã nguồn, không chạy). Loại web-untill không xem được (chương trình, Word/Excel/PowerPoint, file nén) thì Windows mở bằng ứng dụng mặc định.

| Việc trong Finder | Cách làm |
|---|---|
| Mở file / thư mục | Bấm đúp, hoặc `Enter` |
| Quay lại / tiến tới / lên một cấp | `Alt+←` / `Alt+→` / `Alt+↑` (hoặc các nút trên thanh công cụ) |
| Chọn nhiều | `Ctrl`+bấm, `Shift`+bấm, `Ctrl+A` |
| Sao chép, cắt, dán | `Ctrl+C`, `Ctrl+X`, `Ctrl+V` (Windows tự hỏi khi trùng tên, không bao giờ ghi đè ngầm) |
| Xóa | `Delete`: chuyển vào Thùng rác, không xóa vĩnh viễn |
| Đổi tên | `F2` hoặc chuột phải → **Đổi tên** |
| Thư mục mới | `Ctrl+Shift+N` hoặc chuột phải vào chỗ trống |
| Tìm kiếm, tải lại | `Ctrl+F`, `F5` |

Bộ nhớ tạm của Finder (sao chép / cắt) chỉ dùng được giữa các cửa sổ Finder, chưa chung với Explorer.

**Launchpad:** web đã ghim luôn nằm trên Dock. Web chưa ghim chỉ hiện trên Dock khi đang mở và
biến mất khi đóng hết cửa sổ, giống macOS. Icon của Launchpad là file `src/WebUntill/Assets/lp.png`.

**Icon:** lấy icon lớn do trang web khai báo; nếu không có thì hỏi Google Favicon (Google sẽ
biết tên miền đó), cuối cùng là favicon của tab. Có thể tự chọn ảnh trong mục **Sửa…**.

**Tự khởi động:** bật trong Cài đặt. App chạy sau khi bạn đăng nhập Windows.

**Hình nền:** thêm thư mục trong Cài đặt, hoặc chép ảnh vào `Pictures\web-untill`.
Không có ảnh nào thì dùng hình nền có sẵn của Windows.

Dữ liệu (danh sách web, đăng nhập, log) nằm ở `%LOCALAPPDATA%\web-untill`.

## Phát hành

Mỗi lần push lên `main`, GitHub Actions build và tạo Release theo `năm.tháng.lần build`,
ví dụ `26.04.3`. Release có hai file: `web-untill-<bản>-setup.exe` (làm bằng Inno Setup,
script ở `installer/web-untill.iss`) và `.sha256` của nó. Không còn file zip.
Thêm `[skip ci]` vào commit để bỏ qua. Push chỉ sửa file `.md` không tạo Release.
Pull request chỉ build thử và đính kèm file cài đặt, không phát hành.

App so số bản của mình với Release mới nhất (`api.github.com/repos/vinhdubaii/web-untill/releases/latest`),
nên đừng đổi tên file `-setup.exe` và đừng tạo Release không có file này.
Bản build trên máy (số bản `0.0.0`) không tự hỏi cập nhật.

Tự đóng gói trên máy: `dotnet publish src/WebUntill/WebUntill.csproj -c Release -r win-x64 -o out -p:Platform=x64`,
rồi `ISCC /DAppTag=0.0.1 /DAppVersion=0.0.1 /DSourceDir=%CD%\out installer\web-untill.iss` (cần Inno Setup 6.5 trở lên).
