import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { FileText, FolderSearch } from 'lucide-react';
import Badge from '../components/ui/Badge';
import Button from '../components/ui/Button';
import Card from '../components/ui/Card';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { CONTRACT_STATUS_BADGES, CONTRACT_STATUS_LABELS } from '../data/contractStatus';
import { PAYMENT_SHEET_STATUS_LABELS, PRICE_LIST_STATUS_LABELS } from '../data/documentStatus';
import { DOCUMENT_APPROVAL_STATUS_BADGES } from '../data/signingStatus';
import { apiFetch } from '../services/api';
import { formatDate } from '../services/dateFormatting';
import { formatMoney } from '../services/priceFormatting';

const ENDPOINT = '/api/v1/customer-documents';
const CUSTOMER_STATUS = { Active: ['active', 'Đang hoạt động'], Suspended: ['error', 'Tạm ngưng'] };
const PRICE_LIST_BADGES = { ...CONTRACT_STATUS_BADGES, Superseded: 'draft' };

const matches = (search, ...values) =>
  !search || values.some((value) => value?.toLocaleLowerCase('vi-VN').includes(search));

const period = (from, to) => `${formatDate(from)} – ${formatDate(to)}`;

/** Mã hồ sơ: là liên kết khi người xem được mở chi tiết, chỉ là chữ khi không có quyền mở. */
function DocumentCode({ item, to }) {
  return item.canOpen
    ? <Link to={to} className="font-semibold text-[#0284C7] hover:underline tabular-nums">{item.code}</Link>
    : <span className="font-semibold text-[#0F172A] tabular-nums" title="Bạn không có quyền mở chi tiết hồ sơ này">{item.code}</span>;
}

function DocumentTable({ title, columns, rows, emptyTitle, renderRow }) {
  return (
    <Card title={`${title} (${rows.length})`} bodyClassName="overflow-x-auto">
      <table className="w-full text-left text-sm">
        <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]">
          <tr>{columns.map((label) => <th key={label} className="px-4 py-3 font-semibold whitespace-nowrap">{label}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-[#E2E8F0] text-[#475569]">
          {rows.length === 0
            ? <EmptyState colSpan={columns.length} icon={FileText} title={emptyTitle} />
            : rows.map((row) => <tr key={row.id} className="hover:bg-[#F8FAFC]">{renderRow(row)}</tr>)}
        </tbody>
      </table>
    </Card>
  );
}

const Cell = ({ children, className = '' }) => <td className={`px-4 py-3 ${className}`}>{children}</td>;

function CustomerPicker({ onSelect }) {
  const [customers, setCustomers] = useState(null);
  const [error, setError] = useState('');
  const [query, setQuery] = useState('');

  const load = useCallback(() => {
    setError('');
    setCustomers(null);
    apiFetch(ENDPOINT).then(setCustomers).catch((err) => setError(err.message || 'Vui lòng thử lại.'));
  }, []);
  useEffect(load, [load]);

  const search = query.trim().toLocaleLowerCase('vi-VN');
  const rows = (customers ?? []).filter((c) => matches(search, c.code, c.name, c.taxCode));

  return (
    <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-hidden">
      <label className="block p-4 text-sm font-medium text-[#475569]">
        Tìm khách hàng
        <input value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Mã, tên khách hàng hoặc mã số thuế"
          className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] text-sm text-[#0F172A] outline-none focus:border-[#0284C7]" />
      </label>
      <div className="overflow-x-auto">
        <table className="w-full text-left text-sm">
          <thead className="bg-[#F8FAFC] border-y border-[#CBD5E1] text-[#475569]">
            <tr>{['Khách hàng', 'Mã số thuế', 'Trạng thái', 'Thao tác'].map((label) =>
              <th key={label} className={`px-4 py-3 font-semibold ${label === 'Thao tác' ? 'text-right' : ''}`}>{label}</th>)}</tr>
          </thead>
          <tbody className="divide-y divide-[#E2E8F0] text-[#475569]">
            {error ? <ErrorState colSpan={4} title="Không tải được danh sách khách hàng" message={error} onRetry={load} />
              : !customers ? <LoadingState colSpan={4} message="Đang tải danh sách khách hàng…" />
              : rows.length === 0 ? <EmptyState colSpan={4} title={customers.length ? 'Không có khách hàng khớp từ khóa.' : 'Chưa có khách hàng nào.'} />
              : rows.map((customer) => (
                <tr key={customer.id} className="hover:bg-[#F8FAFC]">
                  <Cell>
                    <p className="font-semibold text-[#0F172A]">{customer.name}</p>
                    <p className="mt-1 text-xs tabular-nums">{customer.code}</p>
                  </Cell>
                  <Cell className="tabular-nums">{customer.taxCode}</Cell>
                  <Cell><Badge status={CUSTOMER_STATUS[customer.status]?.[0]} text={CUSTOMER_STATUS[customer.status]?.[1] ?? customer.status} /></Cell>
                  <Cell className="text-right">
                    <Button size="sm" variant="secondary" icon={FolderSearch} aria-label={`Xem hồ sơ của ${customer.name}`}
                      onClick={() => onSelect(customer.id)}>Xem hồ sơ</Button>
                  </Cell>
                </tr>
              ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

function CustomerDocumentTables({ customerId }) {
  const [data, setData] = useState(null);
  const [error, setError] = useState('');
  const [query, setQuery] = useState('');
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let cancelled = false;
    setData(null);
    setError('');
    apiFetch(`${ENDPOINT}/${encodeURIComponent(customerId)}`)
      .then((result) => { if (!cancelled) setData(result); })
      .catch((err) => { if (!cancelled) setError(err.message || 'Vui lòng thử lại.'); });
    return () => { cancelled = true; };
  }, [customerId, reload]);

  const filtered = useMemo(() => {
    const search = query.trim().toLocaleLowerCase('vi-VN');
    const keep = (rows, ...fields) => rows?.filter((row) => matches(search, ...fields.map((field) => row[field])));
    return {
      contracts: keep(data?.contracts, 'code', 'name', 'parentContractCode', 'ownerName'),
      priceLists: keep(data?.priceLists, 'code', 'contractCode', 'ownerName'),
      paymentSheets: keep(data?.paymentSheets, 'code', 'contractCode', 'periodName', 'ownerName'),
    };
  }, [data, query]);

  if (error) return <ErrorState title="Không tải được hồ sơ của khách hàng" message={error} onRetry={() => setReload((n) => n + 1)} />;
  if (!data) return <LoadingState message="Đang tải hồ sơ của khách hàng…" />;

  const emptyTitle = (all, name) => (all.length ? `Không có ${name} khớp từ khóa.` : `Khách hàng chưa có ${name}.`);

  return (
    <div className="space-y-6">
      <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 grid grid-cols-1 md:grid-cols-2 gap-4 items-end">
        <div>
          <p className="font-heading font-bold text-lg text-[#0F172A]">{data.customer.name}</p>
          <p className="text-sm text-[#475569] tabular-nums">{data.customer.code} · MST {data.customer.taxCode}</p>
        </div>
        <label className="text-sm font-medium text-[#475569]">
          Lọc hồ sơ
          <input value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Mã, tên hồ sơ, hợp đồng hoặc người phụ trách"
            className="mt-1.5 w-full h-10 px-3 rounded border border-[#CBD5E1] text-sm text-[#0F172A] outline-none focus:border-[#0284C7]" />
        </label>
      </div>

      {filtered.contracts && (
        <DocumentTable title="Hợp đồng và phụ lục" rows={filtered.contracts} emptyTitle={emptyTitle(data.contracts, 'hợp đồng')}
          columns={['Hợp đồng', 'Trạng thái', 'Hiệu lực', 'Giá trị', 'Người phụ trách']}
          renderRow={(row) => (
            <>
              <Cell className="min-w-[220px]">
                <DocumentCode item={row} to={`/hop-dong/${row.id}`} />
                <p className="mt-1 break-words">{row.name}</p>
                {row.isAddendum && <p className="mt-1 text-xs">Phụ lục của {row.parentContractCode ?? '—'}</p>}
              </Cell>
              <Cell className="whitespace-nowrap"><Badge status={CONTRACT_STATUS_BADGES[row.status]} text={CONTRACT_STATUS_LABELS[row.status] ?? row.status} /></Cell>
              <Cell className="whitespace-nowrap tabular-nums">{period(row.effectiveDate, row.expiryDate)}</Cell>
              <Cell className="whitespace-nowrap tabular-nums">{formatMoney(row.contractValue, row.currency)}</Cell>
              <Cell>{row.ownerName}</Cell>
            </>
          )} />
      )}

      {filtered.priceLists && (
        <DocumentTable title="Bảng giá" rows={filtered.priceLists} emptyTitle={emptyTitle(data.priceLists, 'bảng giá')}
          columns={['Bảng giá', 'Trạng thái', 'Phiên bản', 'Hợp đồng', 'Hiệu lực', 'Người phụ trách']}
          renderRow={(row) => (
            <>
              <Cell><DocumentCode item={row} to={`/bang-gia/${row.id}`} /></Cell>
              <Cell className="whitespace-nowrap"><Badge status={PRICE_LIST_BADGES[row.status] ?? 'draft'} text={PRICE_LIST_STATUS_LABELS[row.status] ?? row.status} /></Cell>
              <Cell className="tabular-nums">v{row.versionNumber}</Cell>
              <Cell className="tabular-nums">{row.contractCode ?? '—'}</Cell>
              <Cell className="whitespace-nowrap tabular-nums">{period(row.effectiveFrom, row.effectiveTo)}</Cell>
              <Cell>{row.ownerName}</Cell>
            </>
          )} />
      )}

      {filtered.paymentSheets && (
        <DocumentTable title="Bảng thanh toán" rows={filtered.paymentSheets} emptyTitle={emptyTitle(data.paymentSheets, 'bảng thanh toán')}
          columns={['Bảng thanh toán', 'Trạng thái', 'Hợp đồng', 'Kỳ sản lượng', 'Tổng cộng', 'Người lập']}
          renderRow={(row) => (
            <>
              <Cell><DocumentCode item={row} to={`/bang-thanh-toan/${row.id}`} />{row.isAdjustment && <p className="mt-1 text-xs">Bảng điều chỉnh</p>}</Cell>
              <Cell className="whitespace-nowrap"><Badge status={DOCUMENT_APPROVAL_STATUS_BADGES[row.status] ?? 'draft'} text={PAYMENT_SHEET_STATUS_LABELS[row.status] ?? row.status} /></Cell>
              <Cell className="tabular-nums">{row.contractCode ?? '—'}</Cell>
              <Cell>{row.periodName}</Cell>
              <Cell className="whitespace-nowrap tabular-nums">{formatMoney(row.grandTotal)}</Cell>
              <Cell>{row.ownerName}</Cell>
            </>
          )} />
      )}
    </div>
  );
}

/** Tra cứu Hợp đồng, Phụ lục, Bảng giá và Bảng thanh toán theo Khách hàng (đề bài mục 4.1). */
export default function CustomerDocumentsPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const customerId = searchParams.get('id');

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
        <div>
          <h1 className="text-2xl font-heading font-bold text-[#0F172A]">Hồ sơ theo khách hàng</h1>
          <p className="text-sm text-[#475569] mt-1">Chọn một khách hàng để xem toàn bộ hợp đồng, phụ lục, bảng giá và bảng thanh toán.</p>
        </div>
        {customerId && <Button variant="secondary" onClick={() => setSearchParams({})}>Chọn khách hàng khác</Button>}
      </div>
      {customerId
        ? <CustomerDocumentTables key={customerId} customerId={customerId} />
        : <CustomerPicker onSelect={(id) => setSearchParams({ id })} />}
    </div>
  );
}
