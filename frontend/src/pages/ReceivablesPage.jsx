import React, { useEffect, useState } from 'react';
import { Link, useLocation, useSearchParams } from 'react-router';
import { ReceivableMetricStrip, ReceivableStatusBadge } from '../components/payment-sheets/ReceivableFigures';
import AlertBanner from '../components/ui/AlertBanner';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import { formatCurrencyAmount } from '../services/customerPortalBilling';
import { listReceivables } from '../services/receivableApi';
import { RECEIVABLE_STATUS_LABELS } from '../services/receivables';

const FILTER_KEYS = ['customerId', 'status', 'dueFrom', 'dueTo'];
const FAILURE_MESSAGES = {
  load: 'Không tải được danh sách công nợ. Vui lòng thử lại.',
  filter: 'Bộ lọc chưa hợp lệ. Hãy sửa các ô được báo lỗi rồi bấm Lọc.',
};
const HEAD_ROW = 'whitespace-nowrap border-b border-[#CBD5E1] bg-[#F8FAFC] text-left text-xs font-semibold text-[#475569]';
const SELECT = 'h-10 w-full rounded border border-[#CBD5E1] bg-white px-3 text-sm text-[#0F172A] outline-none focus:border-[#0284C7]';

/** Ngày trên URL dạng yyyy-MM-dd. URL gõ tay sai thì giữ nguyên chữ để người dùng thấy mà sửa. */
const toFieldDate = (value) => (/^\d{4}-\d{2}-\d{2}$/.test(value) && isoToDmy(value)) || value;

const toForm = (filters) => ({ ...filters, dueFrom: toFieldDate(filters.dueFrom), dueTo: toFieldDate(filters.dueTo) });

function findDateErrors(form) {
  const errors = {};
  for (const key of ['dueFrom', 'dueTo']) {
    if (form[key].trim() && !dmyToIso(form[key])) errors[key] = 'Ngày không đúng định dạng DD/MM/YYYY.';
  }
  const from = dmyToIso(form.dueFrom);
  const to = dmyToIso(form.dueTo);
  if (from && to && from > to) errors.dueFrom = 'Từ ngày phải trước hoặc bằng Đến ngày.';
  return errors;
}

function CustomerName({ name, code, children }) {
  return (
    <td className="px-4 py-3">
      {children ?? <p className="font-medium text-[#0F172A]">{name}</p>}
      <p className="text-xs text-[#64748B]">{code}</p>
    </td>
  );
}

function Amount({ value, className = 'text-[#0F172A]' }) {
  return <td className={`whitespace-nowrap px-4 py-3 text-right tabular-nums ${className}`}>{formatCurrencyAmount(value)}</td>;
}

/** Theo dõi công nợ khách hàng (UC-44, PB-46). Bộ lọc nằm trên URL nên quay lại từ trang chi tiết không bị mất. */
export default function ReceivablesPage() {
  const { search } = useLocation();
  const [searchParams, setSearchParams] = useSearchParams();
  const filters = Object.fromEntries(FILTER_KEYS.map((key) => [key, searchParams.get(key) ?? '']));
  const { customerId, status, dueFrom, dueTo } = filters;

  const [form, setForm] = useState(() => toForm(filters));
  const [fieldErrors, setFieldErrors] = useState({});
  const [data, setData] = useState(null);
  const [failure, setFailure] = useState(null); // null | 'load' (thử lại được) | 'filter' (phải sửa bộ lọc)
  const [loading, setLoading] = useState(true);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    const current = { customerId, status, dueFrom, dueTo };
    setForm(toForm(current));
    setFieldErrors({});
    setFailure(null);
    setLoading(true);

    listReceivables(current)
      .then((response) => {
        if (!cancelled) setData(response);
      })
      .catch((err) => {
        if (cancelled) return;
        const errors = err.errors ?? {};
        setFieldErrors(errors);
        setFailure(Object.keys(errors).length > 0 ? 'filter' : 'load');
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, [customerId, status, dueFrom, dueTo, attempt]);

  const reload = () => setAttempt((n) => n + 1);

  const applyFilters = (next) => {
    // Bộ lọc không đổi thì URL không đổi, effect không tự chạy lại nên phải tải lại ở đây.
    if (FILTER_KEYS.every((key) => (next[key] || '') === filters[key])) reload();
    else setSearchParams(new URLSearchParams(FILTER_KEYS.filter((key) => next[key]).map((key) => [key, next[key]])));
  };

  const updateField = (key, value) => {
    setForm((current) => ({ ...current, [key]: value }));
    setFieldErrors(({ [key]: _, ...rest }) => rest);
  };

  const handleSubmit = (event) => {
    event.preventDefault();
    const errors = findDateErrors(form);
    setFieldErrors(errors);
    if (Object.keys(errors).length > 0) {
      setFailure((current) => current && 'filter');
      return;
    }
    applyFilters({ ...form, dueFrom: dmyToIso(form.dueFrom), dueTo: dmyToIso(form.dueTo) });
  };

  const clearFilters = () => {
    setForm(toForm({ customerId: '', status: '', dueFrom: '', dueTo: '' }));
    setFieldErrors({});
    applyFilters({});
  };

  const customerOptions = data?.customerOptions ?? [];
  const hasAnyReceivable = customerOptions.length > 0;

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Theo dõi công nợ</h1>
        <p className="mt-1 text-sm text-[#475569]">Số phải thu, đã thu và còn nợ của các Bảng thanh toán đã phát hành.</p>
      </div>

      <form onSubmit={handleSubmit} className="rounded-lg border border-[#E2E8F0] bg-white p-4">
        <div className="grid grid-cols-1 items-start gap-4 sm:grid-cols-2 lg:grid-cols-4">
          <div className="flex flex-col gap-1.5">
            <label htmlFor="receivable-customer" className="text-sm font-medium text-[#475569]">Khách hàng</label>
            <select id="receivable-customer" className={SELECT} value={form.customerId} onChange={(e) => updateField('customerId', e.target.value)}>
              <option value="">Tất cả khách hàng</option>
              {form.customerId && !customerOptions.some((c) => c.id === form.customerId) && (
                <option value={form.customerId}>{loading ? 'Đang tải…' : 'Khách hàng đang lọc'}</option>
              )}
              {customerOptions.map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}
            </select>
            {fieldErrors.customerId && <p className="text-xs text-[#BE123C]">{fieldErrors.customerId}</p>}
          </div>
          <div className="flex flex-col gap-1.5">
            <label htmlFor="receivable-status" className="text-sm font-medium text-[#475569]">Trạng thái</label>
            <select id="receivable-status" className={SELECT} value={form.status} onChange={(e) => updateField('status', e.target.value)}>
              <option value="">Tất cả trạng thái</option>
              {form.status && !RECEIVABLE_STATUS_LABELS[form.status] && <option value={form.status}>Trạng thái không hợp lệ</option>}
              {Object.entries(RECEIVABLE_STATUS_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
            {fieldErrors.status && <p className="text-xs text-[#BE123C]">{fieldErrors.status}</p>}
          </div>
          <DateField label="Hạn từ ngày" name="dueFrom" value={form.dueFrom} error={fieldErrors.dueFrom} onChange={(value) => updateField('dueFrom', value)} />
          <DateField label="Hạn đến ngày" name="dueTo" value={form.dueTo} error={fieldErrors.dueTo} onChange={(value) => updateField('dueTo', value)} />
        </div>
        <div className="mt-4 flex justify-end gap-3">
          <Button variant="secondary" onClick={clearFilters}>Xóa bộ lọc</Button>
          <Button type="submit">Lọc</Button>
        </div>
      </form>

      {failure && (
        <div role="alert">
          <AlertBanner type="error" title="Chưa xem được công nợ" message={FAILURE_MESSAGES[failure]}>
            {failure === 'load' && <Button variant="secondary" size="sm" className="mt-3" onClick={reload}>Thử lại</Button>}
          </AlertBanner>
        </div>
      )}

      {loading && <p className="text-sm text-[#475569]">Đang tải công nợ…</p>}

      {!loading && !failure && data && data.items.length === 0 && (
        <div className="rounded-lg border border-[#E2E8F0] bg-white p-8 text-center">
          <p className="text-sm font-semibold text-[#0F172A]">{hasAnyReceivable ? 'Không có khoản phù hợp' : 'Chưa có công nợ'}</p>
          <p className="mt-1 text-sm text-[#475569]">
            {hasAnyReceivable
              ? 'Hãy đổi hoặc xóa bộ lọc để xem các khoản khác.'
              : 'Khoản Công nợ được tạo khi phát hành Bảng thanh toán đã Ký hoàn tất.'}
          </p>
        </div>
      )}

      {!loading && !failure && data && data.items.length > 0 && (
        <>
          <ReceivableMetricStrip
            label="Tổng theo bộ lọc"
            figures={[
              { label: 'Số phải thu', amount: data.totals.totalAmount },
              { label: 'Đã thu', amount: data.totals.paidAmount },
              { label: 'Còn nợ', amount: data.totals.remainingAmount },
              { label: 'Quá hạn', amount: data.totals.overdueAmount, danger: data.totals.overdueAmount > 0 },
            ]}
          />

          <Card title="Tổng hợp theo Khách hàng" subtitle="Bấm vào tên Khách hàng để chỉ xem các khoản của họ. Số tiền tính bằng VND." headerClassName="p-4" bodyClassName="overflow-x-auto">
            <table aria-label="Tổng hợp theo Khách hàng" className="w-full text-sm">
              <thead className={HEAD_ROW}>
                <tr>
                  <th className="px-4 py-3">Khách hàng</th>
                  <th className="px-4 py-3 text-right">Số phải thu</th>
                  <th className="px-4 py-3 text-right">Đã thu</th>
                  <th className="px-4 py-3 text-right">Còn nợ</th>
                  <th className="px-4 py-3 text-right">Quá hạn</th>
                  <th className="px-4 py-3">Hạn gần nhất còn nợ</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#F1F5F9]">
                {data.customers.map((c) => (
                  <tr key={c.customerId} className="hover:bg-[#F8FAFC]">
                    <CustomerName code={c.customerCode}>
                      <button
                        type="button"
                        className="text-left font-semibold text-[#0F766E] hover:underline"
                        onClick={() => applyFilters({ ...filters, customerId: c.customerId })}
                      >
                        {c.customerName}
                      </button>
                    </CustomerName>
                    <Amount value={c.totalAmount} />
                    <Amount value={c.paidAmount} />
                    <Amount value={c.remainingAmount} className="font-semibold text-[#0F172A]" />
                    <Amount value={c.overdueAmount} className={c.overdueAmount > 0 ? 'font-semibold text-[#BE123C]' : 'text-[#475569]'} />
                    <td className="whitespace-nowrap px-4 py-3 tabular-nums text-[#0F172A]">{isoToDmy(c.nearestDueDate) || '—'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>

          <Card title="Các khoản Công nợ" subtitle={`${data.items.length} khoản, mỗi khoản ứng với một Bảng thanh toán. Số tiền tính bằng VND.`} headerClassName="p-4" bodyClassName="overflow-x-auto">
            <table aria-label="Các khoản Công nợ" className="w-full text-sm">
              <thead className={HEAD_ROW}>
                <tr>
                  <th className="px-4 py-3">Bảng thanh toán</th>
                  <th className="px-4 py-3">Khách hàng</th>
                  <th className="px-4 py-3 text-right">Số phải thu</th>
                  <th className="px-4 py-3 text-right">Đã thu</th>
                  <th className="px-4 py-3 text-right">Còn nợ</th>
                  <th className="px-4 py-3">Hạn thanh toán</th>
                  <th className="px-4 py-3">Trạng thái</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#F1F5F9]">
                {data.items.map((item) => (
                  <tr key={item.id} className="hover:bg-[#F8FAFC]">
                    <td className="whitespace-nowrap px-4 py-3">
                      <Link to={`/cong-no/${item.id}${search}`} className="font-semibold text-[#0F766E] hover:underline">{item.paymentSheetCode}</Link>
                    </td>
                    <CustomerName name={item.customerName} code={item.customerCode} />
                    <Amount value={item.totalAmount} />
                    <Amount value={item.paidAmount} />
                    <Amount value={item.remainingAmount} className="font-semibold text-[#0F172A]" />
                    <td className="whitespace-nowrap px-4 py-3 tabular-nums text-[#0F172A]">{isoToDmy(item.dueDate)}</td>
                    <td className="whitespace-nowrap px-4 py-3"><ReceivableStatusBadge status={item.status} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
        </>
      )}
    </div>
  );
}
