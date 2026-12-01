# 🏸 BadmintonStores Web - Frontend Client & Admin Portal

> Ứng dụng Single Page Application (SPA) xây dựng bằng **React 19**, **TypeScript**, **Vite** và **Tailwind CSS v4** phục vụ cả khách hàng mua sắm trực tuyến (Storefront) và bộ phận quản trị cửa hàng cầu lông (Admin Management).

Tài liệu chi tiết toàn bộ kiến trúc hệ thống, backend API và database xem tại:  
👉 **[Root README.md](../README.md)**

---

## 🛠️ Công nghệ sử dụng trong Frontend

- **React 19.2** + **TypeScript 6**
- **Vite 8** + `@vitejs/plugin-react`
- **Tailwind CSS v4** (`@tailwindcss/vite`)
- **Radix UI Primitives** + **shadcn/ui**
- **Form & Validation**: `react-hook-form` + `zod`
- **Icons & Fonts**: `lucide-react`, `@hugeicons/react`, `@fontsource-variable/figtree`
- **Thông báo**: `sonner`
- **HTTP Client**: `axios` (với cấu hình `withCredentials: true` để trao đổi Refresh Token qua HttpOnly Cookie)
- **Đăng nhập Google**: `@react-oauth/google`

---

## 📂 Cấu trúc mã nguồn Frontend

```text
src/
├── app/
│   ├── router.tsx             # Cấu hình định tuyến React Router v7
│   ├── ProtectRoute.tsx       # Bảo vệ các route yêu cầu đăng nhập
│   └── RoleRoute.tsx          # Bảo vệ các route Admin / Staff
├── assets/                    # Hình ảnh, banner, logo
├── components/
│   ├── common/                # Các thành phần tái sử dụng chung
│   └── ui/                    # UI primitives của shadcn/ui (Button, Dialog, Badge,...)
├── features/
│   ├── auth/                  # Đăng nhập, đăng ký, đổi mật khẩu, AuthContext
│   ├── admin/                 # Phân hệ quản trị (Dashboard, Products, Variants, Stocks,...)
│   └── client/                # Phân hệ mua sắm (Storefront, Cart, Checkout, Wishlist,...)
├── lib/
│   ├── api.ts                 # Axios client tập trung
│   ├── formatters.ts          # Định dạng tiền tệ VNĐ và thời gian
│   └── utils.ts               # Tiện ích cn, merge class
└── types/
    └── api.types.ts           # Kiểu dữ liệu ApiResponse chuẩn từ Backend
```

---

## 🚀 Hướng dẫn phát triển

```bash
# Cài đặt thư viện
npm install

# Khởi chạy máy chủ phát triển
npm run dev
# Mở trình duyệt tại: http://localhost:5173

# Kiểm tra kiểu dữ liệu TypeScript
npm run build
```
