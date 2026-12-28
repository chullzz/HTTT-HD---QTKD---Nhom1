import React from 'react';
import { formatCurrencyAmount, formatQuantity, formatTaxRatePercent } from '../../services/customerPortalBilling';

const DEFAULT_EMPTY_MESSAGE = 'Bảng thanh toán này không có dòng dịch vụ nào.';

/** Bảng Dòng thanh toán chỉ đọc, dùng chung cho trang Bảng thanh toán (UC-59) và Hồ sơ chờ xử lý (UC-52). */
export default function PaymentSheetLinesTable({ lines, emptyMessage = DEFAULT_EMPTY_MESSAGE }) {
  if (lines.length === 0) {
    return <p className="p-6 text-sm text-[#475569]">{emptyMessage || DEFAULT_EMPTY_MESSAGE}</p>;
  }

  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569] border-b-2 border-[#CBD5E1]">
          <tr>
            <th className="px-3 py-3">Dịch vụ</th>
            <th className="px-3 py-3">Bảng giá áp dụng</th>
            <th className="px-3 py-3">ĐVT</th>
            <th className="px-3 py-3 text-right">Sản lượng tính phí</th>
            <th className="px-3 py-3 text-right">Đơn giá tại thời điểm tính</th>
            <th className="px-3 py-3 text-right">Thành tiền</th>
            <th className="px-3 py-3 text-right">Thuế suất</th>
            <th className="px-3 py-3 text-right">Tiền thuế</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-[#F1F5F9]">
          {lines.map((line) => (
            <tr key={line.id} className="hover:bg-[#F1F5F9]">
              <td className="px-3 py-3">
                <p className="font-medium text-[#0F172A]">{line.serviceName}</p>
                <p className="text-xs text-[#64748B]">{line.serviceCode}</p>
              </td>
              <td className="px-3 py-3 text-[#475569] whitespace-nowrap">
                <span className="font-medium text-[#0F172A]">{line.priceListCode}</span>{' '}
                <span className="text-xs text-[#64748B]">v{line.priceListVersion}</span>
              </td>
              <td className="px-3 py-3 text-[#475569]">{line.unit}</td>
              <td className="px-3 py-3 text-right tabular-nums text-[#0F172A]">
                {formatQuantity(line.quantity)}
                {line.previousQuantity != null && (
                  <p className="text-xs text-[#64748B]">Trước: {formatQuantity(line.previousQuantity)}</p>
                )}
              </td>
              <td className="px-3 py-3 text-right tabular-nums text-[#0F172A]">
                {formatCurrencyAmount(line.unitPrice)}
                {line.previousUnitPrice != null && line.previousUnitPrice !== line.unitPrice && (
                  <p className="text-xs text-[#64748B]">Trước: {formatCurrencyAmount(line.previousUnitPrice)}</p>
                )}
              </td>
              <td className="px-3 py-3 text-right tabular-nums font-semibold text-[#0F172A]">
                {formatCurrencyAmount(line.lineTotal)}
              </td>
              <td className="px-3 py-3 text-right tabular-nums text-[#475569]">
                {formatTaxRatePercent(line.taxRate)}
              </td>
              <td className="px-3 py-3 text-right tabular-nums text-[#0F172A]">
                {formatCurrencyAmount(line.taxAmount)}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
