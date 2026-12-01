import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ArrowRight, CheckCircle2, Loader2, XCircle } from "lucide-react";
import { toast } from "sonner";
import { createVnPayCheckout } from "@/features/client/services/client-order.service";

export function PaymentResultPage() {
    const [searchParams] = useSearchParams();
    const [isRetrying, setIsRetrying] = useState(false);
    const orderId = Number(searchParams.get("orderId"));
    const orderCode = searchParams.get("orderCode");
    const status = searchParams.get("status");
    const isPaid = status === "success";
    const isRefundPending = status === "refund_pending";
    const canRetry = !isPaid && !isRefundPending && Number.isSafeInteger(orderId) && orderId > 0;

    async function handleRetryPayment() {
        if (!canRetry) return;

        setIsRetrying(true);
        try {
            const checkout = await createVnPayCheckout(orderId);
            if (!checkout?.paymentUrl) {
                throw new Error("Không nhận được liên kết thanh toán VNPay.");
            }
            window.location.assign(checkout.paymentUrl);
        } catch {
            toast.error("Không thể tạo liên kết thanh toán mới. Vui lòng thử lại sau.");
            setIsRetrying(false);
        }
    }

    return (
        <main className="mx-auto flex min-h-[65vh] max-w-2xl items-center px-4 py-16">
            <section className="w-full space-y-6 rounded-3xl border border-slate-200 bg-white p-8 text-center shadow-sm sm:p-12">
                {isPaid ? (
                    <CheckCircle2 className="mx-auto h-16 w-16 text-emerald-500" />
                ) : (
                    <XCircle className="mx-auto h-16 w-16 text-amber-500" />
                )}
                <div className="space-y-2">
                    <h1 className="text-2xl font-black text-slate-900">
                        {isPaid
                            ? "Thanh toán thành công"
                            : isRefundPending
                                ? "Đơn hàng đã hủy - đang chờ hoàn tiền"
                                : "Thanh toán chưa hoàn tất"}
                    </h1>
                    <p className="text-sm text-slate-600">
                        {isPaid
                            ? "VNPay đã xác nhận giao dịch. Đơn hàng đã được cập nhật."
                            : isRefundPending
                                ? "VNPay xác nhận thanh toán sau khi đơn đã hủy. Nhân viên sẽ xử lý hoàn tiền; vui lòng không thanh toán lại."
                                : "Giao dịch chưa được xác nhận. Đơn hàng vẫn được giữ để bạn có thể thử thanh toán lại."}
                    </p>
                    {orderCode && (
                        <p className="pt-2 text-sm font-semibold text-slate-800">
                            Mã đơn hàng: <span className="text-orange-600">{orderCode}</span>
                        </p>
                    )}
                </div>

                <div className="flex flex-col justify-center gap-3 sm:flex-row">
                    {canRetry && (
                        <button
                            type="button"
                            onClick={handleRetryPayment}
                            disabled={isRetrying}
                            className="inline-flex items-center justify-center gap-2 rounded-xl bg-orange-500 px-5 py-3 text-sm font-bold text-white transition-colors hover:bg-orange-600 disabled:cursor-not-allowed disabled:opacity-60"
                        >
                            {isRetrying ? <Loader2 className="h-4 w-4 animate-spin" /> : <ArrowRight className="h-4 w-4" />}
                            Thử thanh toán lại
                        </button>
                    )}
                    <Link
                        to="/products"
                        className="inline-flex items-center justify-center rounded-xl border border-slate-200 px-5 py-3 text-sm font-bold text-slate-700 transition-colors hover:bg-slate-50"
                    >
                        Tiếp tục mua sắm
                    </Link>
                </div>
            </section>
        </main>
    );
}
