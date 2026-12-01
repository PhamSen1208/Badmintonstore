# AGENTS.md - Chỉ thị Tối cao và Nguyên tắc Dự án BadmintonStores

Tài liệu này là **Chỉ thị Thường trực (Standing Instructions)** dành riêng cho AI Coding Assistant khi làm việc trên dự án **BadmintonStores (QLBH)**. Nội dung file này được nạp vào nhận thức ở mọi phiên làm việc và không được phép làm sai lệch.

---

## 1. TỔNG QUAN HỆ THỐNG & KIẾN TRÚC

- **Tên dự án:** BadmintonStores - Hệ thống Quản lý và Bán hàng Dụng cụ Cầu lông.
- **Backend:** 
  - ASP.NET Core 10 Web API, Entity Framework Core, SQL Server.
  - Kiến trúc: **Clean Architecture (Onion)** phân tách 4 tầng nghiêm ngặt:
    - `Domain`: Chứa Entity, Enums.
    - `Application`: Chứa Interfaces, DTOs, Business Logic Contracts.
    - `Infrastructure`: Chứa DbContext, EF Configurations, Service Implementations, Migrations.
    - `Api`: Chứa Controllers, Request/Response Models, Middleware, Static Files (`wwwroot`).
- **Frontend:** 
  - React 19, TypeScript, Vite, Tailwind CSS, Shadcn UI / Radix UI, Lucide React, Sonner Toast.

---

## 2. NGUYÊN TẮC LÀM VIỆC & PHÁT TRIỂN CODE (QUAN TRỌNG NHẤT)

1. **KHÔNG TỰ Ý CHỈNH SỬA CODE BẰNG TOOL:**
   - Luôn hướng dẫn người dùng tự tay viết/dán code từng bước rõ ràng.
   - Giải thích code dễ hiểu, phong cách **Fresher-level**, trong sáng, không over-engineering.
   - Cái nào chưa rõ phải hỏi lại người dùng, không đoán mò hay bịa thông tin.

2. **TUÂN THỦ TRIỆT ĐỂ LUỒNG DỮ LIỆU CLEAN ARCHITECTURE:**
   - Khi thêm mới hoặc chỉnh sửa bất kỳ trường dữ liệu nào, **bắt buộc phải đi qua đủ 5 mắt xích**, tuyệt đối không được bỏ sót tầng API Response:
     ```
     1. Database Entity (Domain) 
     --> 2. Service Query / Command (Infrastructure) 
     --> 3. Application DTO / Result (Application) 
     --> 4. API Response Model & Controller Mapping (Api) 
     --> 5. TypeScript Types & UI Component (Web)
     ```
   - Luôn rà soát đồng bộ: `Controller <--> Response Model <--> DTO <--> Frontend Type`.

3. **QUẢN LÝ DỮ LIỆU & GIT HYGIENE:**
   - Dữ liệu người dùng tải lên (ảnh sản phẩm, tài liệu) nằm trong `wwwroot/uploads/**` tuyệt đối **KHÔNG ĐƯỢC COMMIT LÊN GIT**.
   - Phải duy trì quy tắc trong file `.gitignore`.
   - File `.gitignore` và `AGENTS.md` là cấu hình bắt buộc phải được theo dõi bởi Git.

---

## 3. VŨ KHÍ UI/UX & QUY TẮC THIẾT KẾ (.agents/skills)

Mọi tác vụ liên quan đến **Thiết kế Giao diện, Tái cấu trúc UI, Xây dựng Component, Chọn Màu sắc, Font chữ, Animation** bắt buộc phải kích hoạt và tuân thủ kho tri thức tại thư mục `.agents/skills/`:

### A. Bộ 7 Kỹ năng Cốt lõi:
1. **`ui-ux-pro-max` (`.agents/skills/ui-ux-pro-max/`):**
   - Kho dữ liệu UI/UX lớn nhất: 50+ Styles, 192 Product Palettes, 74 Font Pairings, 119 UX Laws, 22 Stacks.
   - Tra cứu và tuân thủ các quy tắc về:
     - Tỷ lệ tương phản màu sắc chuẩn WCAG (tối thiểu 4.5:1 cho text thường, 3:1 cho text lớn/UI control).
     - Định luật UX: Fitts's Law (vùng bấm tối thiểu 44x44px trên mobile), Miller's Law, Hick's Law.
     - Text layout resilience: Tránh orphan headings, line balance, xử lý text overflow (`line-clamp`, `truncate`).
     - Tối ưu stack **React + Tailwind CSS + Shadcn UI**.
2. **`ui-styling` (`.agents/skills/ui-styling/`):**
   - Tiêu chuẩn component: Shadcn UI + Radix UI nguyên bản, accessible modal, dialog, dropdown, tabs, datatable.
   - Utility-first styling với Tailwind CSS, chuẩn hóa class names, hỗ trợ responsive & Dark Mode.
3. **`design-system` (`.agents/skills/design-system/`):**
   - Token Architecture 3 lớp:
     - *Primitive Tokens:* Định nghĩa giá trị thô (`colors.orange.500`, `spacing.4`).
     - *Semantic Tokens:* Ý nghĩa sử dụng (`color.primary`, `bg.surface`, `border.muted`).
     - *Component Tokens:* Gắn vào từng component cụ thể (`card.border`, `button.primary.hover`).
   - Kết nối chặt chẽ với CSS Variables trong `index.css` và `tailwind.config.js`.
4. **`brand` (`.agents/skills/brand/`):**
   - Định vị thương hiệu **BadmintonStores**: Thể thao, tốc độ, mạnh mẽ, chính hãng, năng động (Volt Orange & Obsidian Navy).
   - Đảm bảo tiếng nói thương hiệu (Voice & Tone) nhất quán trên từng nhãn nút, tiêu đề và thông báo lỗi.
5. **`design`, `banner-design`, `slides`:**
   - Ứng dụng khi thiết kế Banner quảng cáo, Icon SVG chuẩn xác, và các biểu đồ thống kê Chart.js.

---

## 4. QUY TRÌNH THỰC HIỆN KHI LÀM LẠI GIAO DIỆN (UI/UX REVAMP)

Khi người dùng yêu cầu làm lại giao diện cho bất kỳ trang nào:
1. **Bước 1: Tra cứu Tri thức UI/UX:**
   - Đọc trực tiếp hướng dẫn tại `.agents/skills/ui-ux-pro-max/SKILL.md` và các file data/references tương ứng.
   - Xác định rõ: Product Type (E-commerce thể thao), Persona người dùng, Tone màu chủ đạo.
2. **Bước 2: Phân tích Trải nghiệm (UX Audit):**
   - Đánh giá trang hiện tại: Điểm nghẽn thị giác, cấu trúc phân cấp (Hierarchy), khoảng cách (Whitespace), trải nghiệm thao tác di động.
3. **Bước 3: Đề xuất Thiết kế & Hướng dẫn Viết code:**
   - Dùng đúng Design Tokens ngữ nghĩa, tránh dùng màu sắc tùy tiện (hardcoded hex).
   - Component hóa rõ ràng, dễ bảo trì, có state xử lý đầy đủ: *Default, Hover, Active, Disabled, Loading, Error, Empty*.

---
*Ghi nhớ: Không bao giờ được quên các nguyên tắc trong tài liệu này!*

