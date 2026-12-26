import React, { useEffect, useMemo, useState } from 'react';
import { Save } from 'lucide-react';
import AlertBanner from '../ui/AlertBanner';
import Button from '../ui/Button';
import Modal from '../ui/Modal';
import { editPaymentSheet } from '../../services/paymentSheetApi';

function round2(value) {
  return Math.round((value + Number.EPSILON) * 100) / 100;
}

function formatMoney(value) {
  return `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(Number(value ?? 0))} ₫`;
}

export default function EditPaymentSheetModal({ sheet, isOpen, onClose, onSaved }) {
  const [rows, setRows] = useState([]);
  const [editReason, setEditReason] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (!isOpen || !sheet) return;
    setRows(
      (sheet.lines ?? []).map((line) => ({
        lineId: line.id,
        serviceCode: line.serviceCode,
        serviceName: line.serviceName,
        unit: line.unit,
        quantity: String(line.quantity),
        unitPrice: String(line.unitPrice),
        taxRate: Number(line.taxRate ?? 0),
      })),
    );
    setEditReason('');
    setError('');
  }, [isOpen, sheet]);

  const totals = useMemo(() => {
    let subtotal = 0;
    let totalTax = 0;
    for (const row of rows) {
      const q = Number(row.quantity);
      const p = Number(row.unitPrice);
      if (!Number.isFinite(q) || !Number.isFinite(p)) continue;
      const lineTotal = round2(q * p);
      const taxAmount = round2(lineTotal * row.taxRate);
      subtotal += lineTotal;
      totalTax += taxAmount;
    }
    return {
      subtotal: round2(subtotal),
      totalTax: round2(totalTax),
      grandTotal: round2(subtotal + totalTax),
    };
  }, [rows]);

  const updateRow = (lineId, field, value) => {
    setRows((prev) => prev.map((r) => (r.lineId === lineId ? { ...r, [field]: value } : r)));
  };

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (!sheet || saving) return;

    const reason = editReason.trim();
    if (!reason) {
      setError('Vui lòng nhập lý do chỉnh sửa bảng thanh toán.');
      return;
    }

    const parsedLines = [];
    for (const row of rows) {
      const q = Number(row.quantity);
      const p = Number(row.unitPrice);
      if (!Number.isFinite(q) || q <= 0) {
        setError(`Số lượng của dịch vụ ${row.serviceCode} phải lớn hơn 0.`);
        return;
      }
      if (!Number.isFinite(p) || p < 0) {
        setError(`Đơn giá của dịch vụ ${row.serviceCode} không được âm.`);
        return;
      }
      parsedLines.push({ lineId: row.lineId, quantity: q, unitPrice: p });
    }

    if (totals.grandTotal < 0) {
      setError('Tổng tiền thanh toán không được âm.');
      return;
    }

    setSaving(true);
    setError('');
    try {
      const updated = await editPaymentSheet(sheet.id, {
        expectedVersion: sheet.version,
        editReason: reason,
        lines: parsedLines,
      });
      onSaved?.(updated);
    } catch (err) {
      setError(err?.message ?? 'Không thể lưu chỉnh sửa bảng thanh toán.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      isOpen={isOpen}
      onClose={() => {
        if (!saving) onClose();
      }}
      title={`Chỉnh sửa bảng thanh toán ${sheet?.code ?? ''}`}
      size="xl"
      footer={
        <>
          <Button variant="secondary" disabled={saving} onClick={onClose}>
            Hủy
          </Button>
          <Button type="submit" form="edit-payment-sheet-form" icon={Save} disabled={saving}>
            {saving ? 'Đang lưu…' : 'Lưu chỉnh sửa'}
          </Button>
        </>
      }
    >
      <form id="edit-payment-sheet-form" onSubmit={handleSubmit} className="space-y-4 text-sm">
        {error && <AlertBanner type="error" title="Không thể lưu chỉnh sửa" message={error} />}

        <div className="overflow-x-auto rounded-lg border border-slate-200">
          <table className="min-w-full divide-y divide-slate-200 text-xs sm:text-sm">
            <thead className="bg-slate-50 text-left text-xs font-semibold uppercase text-slate-600">
              <tr>
                <th className="px-3 py-2">Dịch vụ</th>
                <th className="px-3 py-2">ĐVT</th>
                <th className="px-3 py-2 text-right">Số lượng</th>
                <th className="px-3 py-2 text-right">Đơn giá (₫)</th>
                <th className="px-3 py-2 text-right">Thành tiền</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {rows.map((row) => {
                const q = Number(row.quantity);
                const p = Number(row.unitPrice);
                const lineTotal = Number.isFinite(q) && Number.isFinite(p) ? round2(q * p) : 0;
                return (
                  <tr key={row.lineId}>
                    <td className="px-3 py-2">
                      <div className="font-medium text-slate-900">{row.serviceName}</div>
                      <div className="text-xs text-slate-500">{row.serviceCode}</div>
                    </td>
                    <td className="px-3 py-2 text-slate-600">{row.unit}</td>
                    <td className="px-3 py-2 text-right">
                      <input
                        type="number"
                        step="0.0001"
                        min="0.0001"
                        value={row.quantity}
                        onChange={(e) => updateRow(row.lineId, 'quantity', e.target.value)}
                        className="w-28 rounded border border-slate-300 px-2 py-1 text-right font-mono text-slate-900 focus:border-teal-600 focus:outline-none"
                      />
                    </td>
                    <td className="px-3 py-2 text-right">
                      <input
                        type="number"
                        step="0.01"
                        min="0"
                        value={row.unitPrice}
                        onChange={(e) => updateRow(row.lineId, 'unitPrice', e.target.value)}
                        className="w-32 rounded border border-slate-300 px-2 py-1 text-right font-mono text-slate-900 focus:border-teal-600 focus:outline-none"
                      />
                    </td>
                    <td className="px-3 py-2 text-right font-mono font-medium text-slate-900">
                      {formatMoney(lineTotal)}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>

        <div className="rounded-lg bg-slate-50 px-4 py-3 text-xs sm:text-sm flex flex-wrap justify-end gap-6">
          <div>Trước thuế: <strong className="font-mono">{formatMoney(totals.subtotal)}</strong></div>
          <div>Thuế: <strong className="font-mono">{formatMoney(totals.totalTax)}</strong></div>
          <div className="text-teal-900">Tổng cộng: <strong className="font-mono">{formatMoney(totals.grandTotal)}</strong></div>
        </div>

        <div>
          <label className="block text-xs font-semibold text-slate-700 mb-1">
            Lý do chỉnh sửa <span className="text-rose-500">*</span>
          </label>
          <textarea
            rows={3}
            required
            maxLength={500}
            value={editReason}
            onChange={(e) => setEditReason(e.target.value)}
            placeholder="Nêu rõ lý do chỉnh sửa số lượng hoặc đơn giá..."
            className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 focus:border-teal-600 focus:outline-none"
          />
        </div>
      </form>
    </Modal>
  );
}
