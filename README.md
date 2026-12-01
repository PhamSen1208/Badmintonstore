# 🏸 BadmintonStores - E-Commerce & Retail Management System

> **Tài liệu tổng quan kiến trúc, công nghệ và hướng dẫn vận hành dự án BadmintonStores.**  
> File này cung cấp cái nhìn toàn diện về hệ thống để lập trình viên hoặc các mô hình AI trong các phiên làm việc tiếp theo có thể nắm bắt ngay lập tức mà không cần rà soát lại toàn bộ codebase.

---

## 📑 Mục lục
1. [Giới thiệu & Phạm vi nghiệp vụ](#1-giới-thiệu--phạm-vi-nghiệp-vụ)
2. [Ngăn xếp công nghệ (Tech Stack)](#2-ngăn-xếp-công-nghệ-tech-stack)
3. [Kiến trúc hệ thống (System Architecture)](#3-kiến-trúc-hệ-thống-system-architecture)
4. [Cấu trúc thư mục (Project Structure)](#4-cấu-trúc-thư-mục-project-structure)
5. [Mô hình Cơ sở Dữ liệu & Thực thể (Database Schema)](#5-mô-hình-cơ-sở-dữ-liệu--thực-thể-database-schema)
6. [Cơ chế Xác thực & Phân quyền (Auth & Security)](#6-cơ-chế-xác-thực--phân-quyền-auth--security)
7. [Luồng nghiệp vụ cốt lõi (Core Business Flows)](#7-luồng-nghiệp-vụ-cốt-lõi-core-business-flows)
8. [Danh mục RESTful API Endpoints](#8-danh-mục-restful-api-endpoints)
9. [Bản đồ Định tuyến Frontend (Frontend Routes)](#9-bản-đồ-định-tuyến-frontend-frontend-routes)
10. [Quy ước Lập trình & Phong cách Code (Coding Conventions)](#10-quy-ước-lập-trình--phong-cách-code-coding-conventions)
11. [Hướng dẫn Cài đặt & Khởi chạy (Getting Started)](#11-hướng-dẫn-cài-đặt--khởi-chạy-getting-started)
12. [Kế hoạch phát triển tiếp theo (Roadmap)](#12-kế-hoạch-phát-triển-tiếp-theo-roadmap)

---

## 1. Giới thiệu & Phạm vi nghiệp vụ

**BadmintonStores** là giải pháp phần mềm kết hợp giữa **Cửa hàng trực tuyến (E-Commerce Storefront)** và **Hệ thống quản lý nội bộ chuỗi cửa hàng (Admin ERP/Backoffice)** chuyên biệt cho lĩnh vực dụng cụ cầu lông (vợt, giày, balo, phụ kiện,...).

### Hai phân hệ hoạt động song song:
1. **Khách hàng (Client Storefront)**:
   - Duyệt xem danh mục sản phẩm theo Thương hiệu (`Brand`), Danh mục (`Category`), khoảng giá, sắp xếp.
   - Xem chi tiết sản phẩm, chọn biến thể kích cỡ (`Size`), trọng lượng (`Weight`: 3U, 4U,...), màu sắc (`Color`).
   - Giỏ hàng (`CartContext`) lưu trữ cục bộ (`localStorage`), hỗ trợ khách vãng lai lẫn đã đăng nhập.
   - Đặt hàng (`Checkout`) với thông tin nhận hàng, áp dụng **Mã giảm giá (Coupon)**, lựa chọn phương thức thanh toán.
   - Quản lý tài khoản cá nhân: Lịch sử đơn mua (`My Orders`), Danh sách yêu thích (`Wishlist`), Đánh giá sản phẩm đã mua (`Product Reviews`), Đổi mật khẩu bảo mật.
2. **Quản trị & Nhân viên (Admin Management Portal)**:
   - **Dashboard doanh thu trực quan**: Biểu đồ Drill-down 4 cấp (`Năm` $\rightarrow$ `Tháng` $\rightarrow$ `Tuần` $\rightarrow$ `Ngày`), thống kê KPI, Top sản phẩm bán chạy, Cảnh báo tồn kho thấp.
   - **Quản lý Danh mục & Thương hiệu**: Phân loại chuẩn hóa sản phẩm.
   - **Quản lý Sản phẩm & Biến thể (Variants)**: Thiết lập giá niêm yết (`Price`), giá khuyến mãi (`SalePrice`), SKU độc nhất.
   - **Quản lý Hình ảnh sản phẩm**: Tải ảnh, đặt ảnh đại diện (`IsPrimary`), thứ tự hiển thị.
   - **Kho hàng & Tồn kho (Warehouses & Stocks)**: Tồn kho theo từng cặp `(Warehouse, Variant)`, điều chỉnh số lượng tồn.
   - **Biến động kho (Inventory Transactions)**: Nhật ký ghi nhận lý do tăng/giảm tồn kho (`Sale`, `Adjustment`, `Return`,...).
   - **Quản lý Đơn hàng (Orders Workflow)**: Xử lý quy trình đơn hàng 5 bước (`Pending` $\rightarrow$ `Confirmed` $\rightarrow$ `Shipping` $\rightarrow$ `Completed` / `Cancelled`), cập nhật trạng thái thanh toán, tự động hoàn trả tồn kho khi hủy.
   - **Quản lý Khách hàng**: Tra cứu khách hàng, lịch sử chi tiêu, khóa/mở khóa tài khoản người dùng (`UserStatus`).
   - **Quản lý Mã giảm giá (Coupons)**: Thiết lập % hoặc tiền cố định, thời hạn, giới hạn số lần dùng, doanh số tối thiểu.
   - **Quản lý Đánh giá sản phẩm**: Kiểm duyệt, xóa đánh giá không phù hợp.

---

## 2. Ngăn xếp công nghệ (Tech Stack)

| Phân hệ | Công nghệ / Thư viện | Phiên bản / Chi tiết |
| :--- | :--- | :--- |
| **Backend Runtime** | .NET (C#) | **.NET 10.0** Web API |
| **Database & ORM** | SQL Server, EF Core | EF Core 10.0 (Code-First, Fluent API, Migrations) |
| **Authentication** | JWT Bearer, Identity Core, Google OAuth | Token 30p, HttpOnly Cookie Refresh Token, `Google.Apis.Auth` |
| **Frontend Framework** | React | **React 19.2** (TypeScript) |
| **Build Tool & Bundler**| Vite | Vite 8 + `@vitejs/plugin-react` |
| **Styling & UI** | Tailwind CSS v4, shadcn/ui | `@tailwindcss/vite`, Radix UI Primitives |
| **Icons & Typography** | Lucide React, Hugeicons, Figtree Font | `@fontsource-variable/figtree`, `lucide-react`, `@hugeicons/react` |
| **Form & Validation** | React Hook Form, Zod | `react-hook-form` v7, `zod` v4, `@hookform/resolvers` |
| **Routing & Client API**| React Router, Axios, Sonner | `react-router-dom` v7, `axios` (withCredentials), `sonner` toasts |

---

## 3. Kiến trúc hệ thống (System Architecture)

Dự án tuân thủ nghiêm ngặt mô hình **Clean Architecture 4 tầng** trên Backend, đảm bảo tính phân tách trách nhiệm (Separation of Concerns) và khả năng mở rộng:

```
[ Client: React 19 SPA ]
          │ (HTTP JSON REST + Cookies)
          ▼
┌────────────────────────────────────────────────────────┐
│ 1. BadmintonStores.Api                                 │
│    Controllers, Middlewares, HTTP Requests/Responses   │
└───────────────────┬────────────────────────────────────┘
                    │ phụ thuộc
                    ▼
┌────────────────────────────────────────────────────────┐
│ 2. BadmintonStores.Application                         │
│    Interfaces, DTOs, Queries, Exceptions, Enums       │
└───────────┬────────────────────────────────┬───────────┘
            │ phụ thuộc                      │ phụ thuộc
            ▼                                ▼
┌────────────────────────┐      ┌────────────────────────┐
│ 3. BadmintonStores.    │      │ 4. BadmintonStores.    │
│    Domain              │◄─────│    Infrastructure      │
│    Entities, Enums     │      │    EF Core, DbContext, │
│    (Core độc lập)      │      │    Service Impls, SQL  │
└────────────────────────┘      └────────────────────────┘
```

### Nguyên tắc phụ thuộc (Dependency Direction):
- `Api` $\rightarrow$ `Application`, `Infrastructure`, `Domain`.
- `Infrastructure` $\rightarrow$ `Application`, `Domain`.
- `Application` $\rightarrow$ `Domain`.
- `Domain` **hoàn toàn độc lập**, không phụ thuộc vào bất kỳ thư viện hay tầng nào khác.
- `Application` **không được tham chiếu** `Api`. 
- **Quy ước Hợp đồng dữ liệu**:
  - `Api Requests / Responses`: Là HTTP Contracts phục vụ giao tiếp qua mạng với Client.
  - `Application DTOs / Results / Queries`: Là Contracts nội bộ giữa tầng Service và Controller.
  - `Domain Entities`: Là các thực thể nghiệp vụ ánh xạ trực tiếp vào Cơ sở dữ liệu.

---

## 4. Cấu trúc thư mục (Project Structure)

```text
QLBH/
├── BadmintonStores.sln                  # Solution Visual Studio / .NET CLI
├── QLBH.md                             # Nhật ký chi tiết tiến trình phát triển và học tập
├── README.md                           # Tài liệu tổng quan dự án (File hiện tại)
│
├── BadmintonStores.Domain/             # Tầng Domain (Core)
│   ├── Entities/                       # 19 Thực thể: Product, Order, User, Customer, Stock,...
│   └── Enums/                          # OrderStatus, PaymentStatus, DiscountType, UserRole,...
│
├── BadmintonStores.Application/        # Tầng Application (Use cases & Interfaces)
│   ├── Common/                         # Exceptions (ValidationException, NotFoundException,...), Security, Settings
│   ├── DTOs/                           # DTOs, Queries, Results cho từng module (Auth, Orders, Products,...)
│   ├── Interfaces/                     # Hợp đồng Services: IOrderService, IAuthService, IStockService,...
│   └── Validators/                     # Bộ kiểm tra tính hợp lệ dữ liệu
│
├── BadmintonStores.Infrastructure/     # Tầng Infrastructure (Data access & Service Implementations)
│   ├── Configurations/                 # Fluent API cấu hình bảng (Entity Configurations)
│   ├── Data/                           # AppDbContext (khai báo 19 DbSets)
│   ├── Migrations/                     # Toàn bộ lịch sử di chuyển schema EF Core
│   ├── Seed/                           # DbSeeder dữ liệu mẫu ban đầu
│   └── Services/                       # Cài đặt cụ thể: OrderService, AuthService, DashboardService,...
│
├── BadmintonStores.Api/                # Tầng Presentation / Web API
│   ├── Controllers/                    # 16 REST Controllers (Orders, Auth, Products, Dashboard,...)
│   ├── Middlewares/                    # ExceptionHandlingMiddleware chuẩn hóa mã lỗi
│   ├── Requests/                       # HTTP Body request payloads
│   ├── Responses/                      # HTTP Response models & generic ApiResponse<T>
│   ├── appsettings.json                # Cấu hình Chuỗi kết nối SQL Server, JWT Key
│   └── Program.cs                      # Cấu hình DI, CORS, JWT Bearer, Pipeline Middleware
│
└── BadmintonStores.Web/                # Ứng dụng Frontend (React + TypeScript + Vite)
    ├── index.html                      # HTML root
    ├── vite.config.ts                  # Cấu hình Vite & Tailwind v4
    ├── package.json                    # Khai báo dependencies
    ├── src/
    │   ├── app/                        # Router (`router.tsx`), `ProtectedRoute.tsx`, `RoleRoute.tsx`
    │   ├── assets/                     # Hình ảnh, banner cầu lông, logo
    │   ├── components/                 # UI Primitives: button, input, dialog, card, badge, sonner
    │   ├── features/                   # Cấu trúc theo Feature module:
    │   │   ├── auth/                   # Login, Register, useAuth, AuthContext, Zod schemas
    │   │   ├── admin/                  # Dashboard, Products, Variants, Orders, Warehouses, Stocks,...
    │   │   └── client/                 # Storefront: Products, Cart, Checkout, Profile, Wishlist, Reviews
    │   ├── lib/                        # Axios client (`api.ts`), formatters tiền tệ / ngày tháng
    │   └── types/                      # Định nghĩa kiểu dùng chung (`api.types.ts`)
```

---

## 5. Mô hình Cơ sở Dữ liệu & Thực thể (Database Schema)

Hệ thống bao gồm **19 bảng** được ánh xạ thông qua EF Core Code-First:

```mermaid
erDiagram
    USERS ||--|| CUSTOMERS : "1 - 1"
    USERS ||--o{ REFRESH_TOKENS : "1 - n"
    CUSTOMERS ||--o{ CUSTOMER_ADDRESSES : "1 - n"
    CUSTOMERS ||--o{ ORDERS : "1 - n"
    CUSTOMERS ||--o{ WISH_LISTS : "1 - n"
    CUSTOMERS ||--o{ PRODUCT_REVIEWS : "1 - n"
    CUSTOMERS ||--o{ COUPON_HISTORIES : "1 - n"
    
    BRANDS ||--o{ PRODUCTS : "1 - n"
    CATEGORIES ||--o{ PRODUCTS : "1 - n"
    PRODUCTS ||--o{ PRODUCT_IMAGES : "1 - n"
    PRODUCTS ||--o{ PRODUCT_VARIANTS : "1 - n"
    PRODUCTS ||--o{ WISH_LISTS : "1 - n"
    PRODUCTS ||--o{ PRODUCT_REVIEWS : "1 - n"

    WAREHOUSES ||--o{ STOCKS : "1 - n"
    PRODUCT_VARIANTS ||--o{ STOCKS : "1 - n"
    PRODUCT_VARIANTS ||--o{ ORDER_DETAILS : "1 - n"
    PRODUCT_VARIANTS ||--o{ INVENTORY_TRANSACTIONS : "1 - n"
    WAREHOUSES ||--o{ INVENTORY_TRANSACTIONS : "1 - n"

    ORDERS ||--o{ ORDER_DETAILS : "1 - n"
    ORDERS ||--o{ PAYMENTS : "1 - n"
    ORDERS ||--o{ COUPON_HISTORIES : "1 - n"
    COUPONS ||--o{ COUPON_HISTORIES : "1 - n"
```

### Chi tiết các thực thể chính:
1. `Users`: Tài khoản đăng nhập (`Email`, `Phone`, `PasswordHash`, `Role`: Admin/Staff/Customer, `Status`: Active/Locked).
2. `Customers`: Hồ sơ khách mua hàng (`CustomerCode`, `FullName`, `Gender`, `DateOfBirth`, liên kết `UserId`).
3. `Products`: Thông tin chung của sản phẩm (`ProductCode`, `ProductName`, `BasePrice`, `Description`, `Warranty`, `BrandId`, `CategoryId`).
4. `ProductVariants`: Đơn vị bán hàng thực tế (SKU, `Price` - giá niêm yết, `SalePrice` - giá khuyến mãi $\le$ giá bán, `Color`, `Size`, `Weight`).
5. `Stocks`: Tồn kho vật lý theo cặp `(WarehouseId, ProductVariantId)` kèm `Quantity` và `ReservedQuantity`.
6. `Warehouses`: Danh mục kho bãi (`WarehouseCode`, `WarehouseName`, `Address`, `Status`).
7. `Orders`: Đơn mua hàng (`OrderCode`, `CustomerId`, `Status`, `PaymentStatus`, `Subtotal`, `DiscountAmount`, `ShippingFee`, `TaxAmount`, `TotalAmount`, `CouponCode`, Thông tin giao hàng).
8. `OrderDetails`: Snapshot chi tiết mặt hàng trong đơn (`ProductVariantId`, `UnitPrice`, `Quantity`, `LineTotal`).
9. `Payments`: Bản ghi thanh toán (`PaymentMethod`, `PaymentStatus`, `Amount`, `PaidAt`).
10. `InventoryTransactions`: Lịch sử biến động kho (`WarehouseId`, `ProductVariantId`, `TransactionType`: Sale/Adjustment/..., `QuantityBefore`, `ChangedQuantity`, `QuantityAfter`).
11. `Coupons` & `CouponHistories`: Khuyến mãi (% hoặc VNĐ, hạn sử dụng, điều kiện đơn tối thiểu, hạn mức tối đa, lịch sử đã dùng).
12. `WishLists`: Danh sách sản phẩm ưa thích của khách hàng (`CustomerId`, `ProductId`).
13. `ProductReviews`: Đánh giá 1-5 sao và bình luận của khách, cờ kiểm chứng `IsVerifiedPurchase`.
14. `RefreshTokens`: Token xoay vòng bảo mật (`TokenHash` SHA256, `ExpiresAt`, `RevokedAt`, `ReplacedByTokenHash`).

---

## 6. Cơ chế Xác thực & Phân quyền (Auth & Security)

Hệ thống áp dụng kiến trúc xác thực Stateless JWT kết hợp State-managed Refresh Token:

1. **Access Token (JWT)**:
   - Thời hạn: **30 phút**.
   - Lưu trữ tại Frontend: Hoàn toàn trong bộ nhớ RAM (`AuthContext`), không lưu vào `localStorage` nhằm chống XSS.
   - Chứa các Claims: `nameid` (UserId), `email`, `role` (`Admin`, `Staff`, `Customer`).
2. **Refresh Token (HttpOnly Cookie)**:
   - Được tạo tự động khi Đăng ký / Đăng nhập.
   - Chuỗi ngẫu nhiên bảo mật cao được băm bằng SHA-256 trước khi lưu vào bảng `RefreshTokens` trong database.
   - Gửi về trình duyệt dưới dạng Cookie `HttpOnly; SameSite=Lax` (hoặc `Secure` trên Production) ngăn ngừa mã độc JavaScript đánh cắp.
   - Hỗ trợ **Token Rotation**: Mỗi lần cấp lại Access Token mới, Refresh Token cũ bị vô hiệu hóa (`RevokedAt`) và thay bằng Refresh Token mới.
   - Khi Đăng xuất (`/api/auth/logout`): Vô hiệu hóa token trong DB và xóa cookie tại trình duyệt.
3. **Phân quyền Role-based**:
   - `Admin`: Toàn quyền hệ thống, bao gồm phân tích doanh thu, quản lý khách hàng, kho bãi.
   - `Staff`: Quản lý nghiệp vụ bán hàng, kho, xử lý đơn, cập nhật trạng thái đơn hàng.
   - `Customer`: Mua sắm, quản lý giỏ hàng, đặt hàng, quản lý đơn cá nhân, viết đánh giá.
4. **Hỗ trợ Google OAuth 2.0**:
   - Sử dụng thư viện `@react-oauth/google` tại Frontend và xác thực Google ID Token bằng `GoogleJsonWebSignature` tại Backend. Tự động liên kết hoặc tạo tài khoản mới nếu lần đầu đăng nhập.

---

## 7. Luồng nghiệp vụ cốt lõi (Core Business Flows)

### 🛒 1. Luồng Tạo đơn hàng & Trừ kho (Create Order Flow)
```
Client gửi Order Payload (VariantId, Qty, CouponCode, Info)
                     │
                     ▼
OrdersController -> OrderService.CreateOrderAsync
                     │
 1. Kiểm tra tồn tại Customer & Warehouse
 2. Nhóm trùng VariantId (tránh bypass kiểm tra số lượng)
 3. Tải thông tin Variant & Tính toán đơn giá độc lập từ DB (Không tin cậy giá Client gửi lên)
 4. Kiểm tra số lượng tồn kho (Stocks) >= Số lượng đặt mua
 5. Xác thực & Tính toán giảm giá Coupon (nếu có)
 6. Mở Database Transaction nguyên tử:
    ├── Tạo bản ghi Order & OrderDetails
    ├── Trừ Stock.Quantity theo từng Variant
    ├── Ghi nhận InventoryTransactions (Type = Sale, ChangedQuantity < 0)
    ├── Ghi nhận Payment (Cash / BankTransfer,...)
    └── Ghi nhận CouponHistory (nếu có áp dụng coupon)
 7. Commit Transaction & trả về CreateOrderResult
```

### ❌ 2. Luồng Hủy đơn hàng & Hoàn kho (Cancel Order Flow)
- Cho phép khách hàng hoặc nhân viên hủy đơn khi đơn chưa hoàn thành.
- Mở DB Transaction:
  - Tải toàn bộ `OrderDetails` của đơn.
  - Cộng hoàn lại số lượng tồn kho `Stock.Quantity += detail.Quantity`.
  - Ghi nhận `InventoryTransaction` hoàn trả (ReferenceType = Order).
  - Cập nhật `Order.Status = Cancelled`.
  - Commit Transaction.

### 🔄 3. Vòng đời đơn hàng 5 trạng thái
```
Pending (Chờ duyệt) ──> Confirmed (Đã xác nhận) ──> Shipping (Đang giao) ──> Completed (Hoàn thành)
       │                         │                         │
       └─────────────────────────┴─────────────────────────┴───────────────> Cancelled (Đã hủy)
```
- Khi đơn hàng chuyển sang `Completed`, hệ thống tự động cập nhật `PaymentStatus = Paid` nếu đơn chưa được đánh dấu thanh toán trước đó.

### 📊 4. Báo cáo Doanh thu Tương tác (Drill-down Dashboard)
- Tầng Backend tính toán tổng hợp doanh thu và số đơn theo các cấp:
  - Cấp 1: 12 Tháng trong Năm được chọn.
  - Cấp 2: Các Tuần trong Tháng khi bấm vào một cột Tháng.
  - Cấp 3: Các Ngày trong Tuần khi bấm vào một cột Tuần.
- Cho phép xem nhanh danh sách đơn hàng vừa phát sinh, top sản phẩm có lượt bán cao nhất và danh sách sản phẩm sắp hết hàng ($\le 10$ sản phẩm).

---

## 8. Danh mục RESTful API Endpoints

Hệ thống cung cấp **16 Controller API** với đầy đủ phân quyền:

| Phân hệ / Controller | HTTP Method & Path | Phân quyền | Chức năng chính |
| :--- | :--- | :--- | :--- |
| **Auth** | `POST /api/auth/register` | Public | Đăng ký tài khoản khách hàng mới |
| | `POST /api/auth/login` | Public | Đăng nhập hệ thống (Email + Password) |
| | `POST /api/auth/google` | Public | Đăng nhập nhanh qua tài khoản Google |
| | `POST /api/auth/refresh` | Public | Cấp mới Access Token bằng Refresh Token Cookie |
| | `POST /api/auth/logout` | Public | Đăng xuất và thu hồi Refresh Token |
| | `GET /api/auth/me` | Authenticated | Lấy thông tin tài khoản hiện tại |
| | `POST /api/auth/change-password` | Authenticated | Đổi mật khẩu cá nhân |
| **Products** | `GET /api/products` | Public | Lấy danh sách sản phẩm (tìm kiếm, lọc, phân trang) |
| | `GET /api/products/{id}` | Public | Lấy thông tin chi tiết 1 sản phẩm |
| | `POST /api/products` | Admin/Staff | Thêm mới sản phẩm |
| | `PUT /api/products/{id}` | Admin/Staff | Chỉnh sửa sản phẩm |
| | `PATCH /api/products/{id}/status` | Admin/Staff | Bật/Tắt trạng thái sản phẩm |
| **Product Variants** | `GET /api/products/{productId}/variants` | Public | Danh sách biến thể của sản phẩm |
| | `POST /api/products/{productId}/variants` | Admin/Staff | Tạo biến thể mới (SKU, giá, màu, size) |
| | `PUT /api/product-variants/{id}` | Admin/Staff | Cập nhật thông tin biến thể |
| | `PATCH /api/product-variants/{id}/status` | Admin/Staff | Bật/Tắt trạng thái biến thể |
| **Product Images** | `GET /api/products/{productId}/images` | Public | Lấy danh sách ảnh sản phẩm |
| | `POST /api/products/{productId}/images` | Admin/Staff | Tải thêm ảnh cho sản phẩm |
| | `DELETE /api/products/images/{imageId}` | Admin/Staff | Xóa ảnh |
| | `PATCH /api/products/images/{imageId}/primary` | Admin/Staff | Đặt làm ảnh đại diện |
| **Brands** | `GET /api/brands`, `GET /api/brands/{id}` | Public | Lấy danh mục thương hiệu |
| | `POST`, `PUT`, `DELETE /api/brands/{id}` | Admin/Staff | Quản lý CRUD thương hiệu |
| **Categories** | `GET /api/categories`, `GET /api/categories/{id}` | Public | Lấy danh mục nhóm hàng |
| | `POST`, `PUT`, `DELETE /api/categories/{id}`| Admin/Staff | Quản lý CRUD phân loại hàng |
| **Warehouses** | `GET /api/warehouses`, `GET /api/warehouses/{id}` | Admin/Staff | Danh sách & chi tiết kho hàng |
| | `POST`, `PUT`, `PATCH /api/warehouses/{id}/status` | Admin/Staff | Quản trị thông tin kho |
| **Stocks** | `GET /api/warehouses/{warehouseId}/stocks` | Admin/Staff | Danh sách tồn kho theo từng kho |
| | `POST /api/stocks` | Admin/Staff | Khởi tạo số lượng tồn ban đầu |
| | `PATCH /api/stocks/{stockId}` | Admin/Staff | Điều chỉnh số lượng tồn kho thực tế |
| **Inventory Tx** | `GET /api/inventory-transactions` | Admin/Staff | Nhật ký tra cứu biến động kho |
| **Orders** | `POST /api/orders` | Public / Auth | Đặt mua đơn hàng mới (tính toán độc lập) |
| | `GET /api/orders/{orderId}` | Authenticated | Chi tiết đơn hàng |
| | `GET /api/orders` | Authenticated | Danh sách đơn hàng (hỗ trợ lọc theo trạng thái) |
| | `PATCH /api/orders/{orderId}/cancel` | Authenticated | Hủy đơn và tự động hoàn trả tồn kho |
| | `PATCH /api/orders/{orderId}/note` | Admin/Staff | Cập nhật ghi chú nội bộ của đơn hàng |
| | `PATCH /api/orders/{orderId}/status` | Admin/Staff | Cập nhật vòng đời đơn (Pending $\rightarrow$ Completed) |
| | `PATCH /api/orders/{orderId}/payment-status` | Admin/Staff | Cập nhật trạng thái thanh toán |
| **Customers** | `GET /api/customers`, `GET /api/customers/{id}` | Admin/Staff | Tra cứu & quản lý danh sách khách hàng |
| | `PATCH /api/customers/{id}/toggle-status` | Admin/Staff | Khóa / Mở khóa tài khoản khách hàng |
| | `GET /api/customers/me`, `PUT /api/customers/me` | Authenticated | Xem và cập nhật hồ sơ cá nhân |
| **Customer Addresses** | `GET`, `POST`, `PUT`, `DELETE /api/customer-addresses` | Authenticated | Quản lý sổ địa chỉ giao hàng của khách |
| **Coupons** | `GET /api/coupons`, `POST`, `PUT /api/coupons` | Admin/Staff | Quản trị mã giảm giá |
| | `PATCH /api/coupons/{id}/toggle-status` | Admin/Staff | Bật / Tắt hiệu lực mã giảm giá |
| | `POST /api/coupons/validate` | Authenticated | Kiểm tra mã và tính tiền giảm tại Checkout |
| **Reviews** | `GET /api/reviews/product/{productId}` | Public | Đọc đánh giá và tóm tắt sao của sản phẩm |
| | `POST /api/reviews` | Authenticated | Gửi đánh giá cho sản phẩm đã mua |
| | `GET /api/reviews/admin`, `DELETE /api/reviews/{id}` | Admin/Staff | Kiểm duyệt và xóa đánh giá |
| **Wishlist** | `GET /api/wishlist`, `GET /api/wishlist/ids` | Authenticated | Lấy danh sách sản phẩm yêu thích |
| | `POST /api/wishlist/toggle` | Authenticated | Thêm / Xóa nhanh sản phẩm yêu thích |
| **Dashboard** | `GET /api/dashboard/overview` | Admin/Staff | Lấy toàn bộ số liệu KPI & Biểu đồ trang chủ |
| | `GET /api/dashboard/revenue` | Admin/Staff | Lấy dữ liệu biểu đồ doanh thu theo Drill-down |

---

## 9. Bản đồ Định tuyến Frontend (Frontend Routes)

### 1. Phân hệ Khách hàng & Bán lẻ (`PublicLayout`):
- `/`: Trang chủ cửa hàng (Hero Banner, Danh mục nổi bật, Sản phẩm mới nhất, Đánh giá thực tế).
- `/products`: Trang danh sách sản phẩm (tìm kiếm từ khóa, lọc thương hiệu, danh mục, giá, phân trang).
- `/products/:productId`: Trang chi tiết sản phẩm (chọn biến thể màu sắc, size, xem ảnh, đánh giá, thêm vào giỏ).
- `/cart`: Trang giỏ hàng (tăng giảm số lượng, xóa sản phẩm, tổng tiền tạm tính).
- `/checkout`: Trang thanh toán (chọn địa chỉ nhận hàng, áp dụng coupon, ghi chú, chọn thanh toán).
- `/order-success`: Trang thông báo đặt hàng thành công.
- `/stores`, `/about`, `/news`, `/recruitment`: Các trang giới thiệu cửa hàng, tin tức, tuyển dụng.

### 2. Phân hệ Tài khoản Khách hàng (`AccountLayout` - `ProtectedRoute`):
- `/profile`: Cập nhật thông tin cá nhân (Họ tên, ngày sinh, số điện thoại, giới tính).
- `/account/orders`: Lịch sử đơn hàng, xem chi tiết và hủy đơn.
- `/account/wishlist`: Danh mục các sản phẩm đã yêu thích.
- `/account/security`: Đổi mật khẩu tài khoản.

### 3. Phân hệ Quản trị (`AdminLayout` - `RoleRoute`: `Admin`, `Staff`):
- `/admin`: Dashboard điều hành doanh thu tương tác, KPI, top bán chạy.
- `/admin/products`: Quản lý danh sách sản phẩm và bộ lọc.
- `/admin/products/:productId/variants`: Quản lý danh sách SKU biến thể theo từng sản phẩm.
- `/admin/brands`: Quản lý thương hiệu.
- `/admin/categories`: Quản lý danh mục.
- `/admin/warehouses`: Quản lý thông tin kho bãi.
- `/admin/warehouses/:warehouseId/stocks`: Quản lý và điều chỉnh tồn kho.
- `/admin/inventory-transactions`: Nhật ký tra cứu biến động xuất/nhập/điều chỉnh kho.
- `/admin/orders`: Quản lý đơn hàng, đổi trạng thái đơn, đổi trạng thái thanh toán.
- `/admin/customers`: Danh sách khách hàng, thống kê số đơn/tổng chi tiêu, khóa/mở tài khoản.
- `/admin/coupons`: Quản trị danh sách mã giảm giá, thiết lập khuyến mãi.
- `/admin/reviews`: Kiểm duyệt đánh giá khách hàng.

---

## 10. Quy ước Lập trình & Phong cách Code (Coding Conventions)

1. **Xử lý Ngoại lệ chuẩn hóa**:
   - Sử dụng các Exception tùy biến thuộc `BadmintonStores.Application.Common.Exceptions`:
     - `ValidationException` $\rightarrow$ Trả về HTTP 400 Bad Request kèm mã lỗi nghiệp vụ.
     - `NotFoundException` $\rightarrow$ Trả về HTTP 404 Not Found.
     - `InsufficientStockException` $\rightarrow$ Trả về HTTP 409 Conflict khi tồn kho không đủ.
   - Toàn bộ exception được bắt tại `ExceptionHandlingMiddleware` và đóng gói dưới định dạng `ApiResponse<T>`.
2. **Quy tắc Tính toán Tiền tệ & Giá cả**:
   - **Tuyệt đối không** tin cậy `UnitPrice` hoặc `TotalAmount` gửi từ Frontend lên.
   - Mọi phép tính toán (Subtotal, Giảm giá Coupon, Thuế, Tổng thanh toán) bắt buộc phải do `OrderService` truy vấn từ Database và tính toán nội bộ.
3. **Quản lý State ở Frontend**:
   - Lưu trữ Auth State trong `AuthContext` (Token in-memory, user profile). Tự động phục hồi phiên (`bootstrap`) qua `/api/auth/refresh` khi F5 trình duyệt.
   - Giỏ hàng (`CartContext`) đồng bộ tức thì với `localStorage`.
   - Thông báo người dùng sử dụng thư viện `sonner` (`toast.success`, `toast.error`).
   - Format tiền tệ VNĐ và thời gian chuẩn hóa qua thư viện dùng chung `src/lib/formatters.ts`.

---

## 11. Hướng dẫn Cài đặt & Khởi chạy (Getting Started)

### 📋 Yêu cầu môi trường:
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) (khuyến nghị phiên bản LTS từ v20 trở lên)
- [SQL Server](https://www.microsoft.com/sql-server/) (phiên bản 2019/2022 hoặc LocalDB)

### ⚙️ Cấu hình Backend:
Chỉnh sửa chuỗi kết nối trong [BadmintonStores.Api/appsettings.json](file:///d:/D%E1%BB%B1%20%C3%A1n%20code/QLBH/BadmintonStores.Api/appsettings.json):
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=YOUR_SERVER_NAME;Database=BadmintonStoresDb;User Id=sa;Password=YOUR_PASSWORD;TrustServerCertificate=True;Encrypt=True"
  },
  "Jwt": {
    "Issuer": "BadmintonStores",
    "Audience": "BadmintonStores.Client",
    "SecretKey": "badminton-stores-secret-key-thang-nao-mo-key-chat-cut-tay",
    "AccessTokenMinutes": 30
  }
}
```

### ⚙️ Cấu hình Frontend:
Kiểm tra file [BadmintonStores.Web/.env](file:///d:/D%E1%BB%B1%20%C3%A1n%20code/QLBH/BadmintonStores.Web/.env):
```env
VITE_API_BASE_URL=http://localhost:5006
VITE_GOOGLE_CLIENT_ID=YOUR_GOOGLE_CLIENT_ID.apps.googleusercontent.com
```

### 🚀 Khởi chạy hệ thống:

**1. Chạy Backend API:**
```bash
# Tại thư mục gốc dự án:
dotnet run --project .\BadmintonStores.Api
# API lắng nghe tại: http://localhost:5006 (Database tự động migrate & seed dữ liệu nếu là lần đầu chạy)
```

**2. Chạy Frontend:**
```bash
cd BadmintonStores.Web
npm install
npm run dev
# Giao diện Web mở tại: http://localhost:5173
```

### 👤 Dữ liệu khởi tạo mẫu (DbSeeder):
- Tài khoản khách hàng mẫu: `customer1@example.com`
- Để tạo tài khoản `Admin`: Đăng ký tài khoản thông thường qua trang `/register`, sau đó cập nhật cột `Role = 0` (Admin) trong bảng `Users` tại Database rồi đăng nhập lại.

---

## 12. Kế hoạch phát triển tiếp theo (Roadmap)

Dự án đã hoàn thiện trọn vẹn phần lớn nghiệp vụ cốt lõi từ Core Bán hàng, Kho, Tồn kho, Khách hàng, Đơn hàng, Mã giảm giá, Đánh giá, cho tới Báo cáo thống kê Dashboard đa cấp. Các hạng mục có thể tiếp tục hoàn thiện cùng AI:

1. **Cổng thanh toán trực tuyến**:
   - Tích hợp VNPay / MoMo / ZaloPay IPN (Instant Payment Notification).
2. **Quản lý Vận chuyển & Giao hàng (Shipment Tracking)**:
   - Tích hợp API đơn vị vận chuyển (Giao Hàng Nhanh, Giao Hàng Tiết Kiệm) để in vận đơn và đồng bộ trạng thái giao hàng.
3. **Quản lý Nhập hàng & Nhà cung cấp (Suppliers & Purchase Orders)**:
   - Nghiệp vụ tạo đơn nhập hàng từ nhà cung cấp, tăng tồn kho qua phiếu nhập kho chính thức.
4. **Kiểm thử tự động (Unit & Integration Tests)**:
   - Viết test suite cho `OrderService`, `CouponService`, `AuthService` với xUnit / Moq.
