import React, { useEffect, useRef, useState } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import { Plus, Trash2, Send, ArrowLeft } from 'lucide-react';
import Button from '../components/ui/Button';
import InputField from '../components/ui/InputField';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import Modal from '../components/ui/Modal';
import AlertBanner from '../components/ui/AlertBanner';
import { apiFetch, apiDownload, getCurrentUser } from '../services/api';
import useDevUserId from '../hooks/useDevUserId';
import { formatPrice } from '../services/priceFormatting';

const inputClass = 'w-full h-10 px-3 border border-[#CBD5E1] rounded bg-white focus:outline-[#0284C7] disabled:bg-slate-100';
const statusNames = { Draft: 'Nháp', PendingApproval: 'Chờ duyệt', Approved: 'Đã duyệt', Active: 'Đang áp dụng', Rejected: 'Từ chối', RevisionRequested: 'Yêu cầu sửa', Superseded: 'Bị thay thế', Expired: 'Hết hiệu lực' };
const newLine = () => ({ key: crypto.randomUUID(), serviceId: '', unitPrice: '', note: '' });
const badgeClass = status => status === 'PendingApproval' ? 'bg-amber-50 text-amber-800'
  : ['Approved', 'Active'].includes(status) ? 'bg-green-50 text-green-800'
  : status === 'Rejected' ? 'bg-rose-50 text-rose-800' : 'bg-slate-100 text-slate-600';

export default function PriceListPage() {
  const { priceListId } = useParams();
  const { pathname } = useLocation();
  const userId = useDevUserId();
  return <PriceListWorkspace key={`${userId}:${priceListId ?? pathname}`} id={priceListId} creating={pathname.endsWith('/tao-moi')} />;
}

function PriceListWorkspace({ id, creating }) {
  const navigate = useNavigate();
  const [rows, setRows] = useState([]);
  const [detail, setDetail] = useState(null);
  const [lookup, setLookup] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [errors, setErrors] = useState({});
  const [busy, setBusy] = useState(false);
  const busyRef = useRef(false);
  const replay = useRef(null);
  const [confirm, setConfirm] = useState(false);
  const [files, setFiles] = useState([]);
  const [form, setForm] = useState({ customerId: '', contractId: '', serviceGroupId: '', startDate: '', endDate: '', note: '', lines: [newLine()] });

  useEffect(() => {
    const controller = new AbortController();
    async function load() {
      try {
        if (creating || id) setLookup(await apiFetch('/api/v1/pricelists/lookups', { signal: controller.signal }));
        if (id) setDetail(await apiFetch(`/api/v1/pricelists/${id}`, { signal: controller.signal }));
        else if (!creating) setRows(await apiFetch('/api/v1/pricelists', { signal: controller.signal }));
      } catch (err) { if (err.name !== 'AbortError') setError({ message: err.status === 403 ? 'Chức năng Bảng giá dành cho Kinh doanh. Người duyệt mở Hồ sơ trong danh sách chờ duyệt.' : err.message }); }
      finally { if (!controller.signal.aborted) setLoading(false); }
    }
    load();
    return () => controller.abort();
  }, [creating, id]);

  const change = (field, value) => setForm(previous => ({ ...previous, [field]: value }));
  const changeLine = (index, field, value) => setForm(previous => ({ ...previous, lines: previous.lines.map((line, i) => i === index ? { ...line, [field]: value } : line) }));
  const fieldError = name => errors[name]?.join(' ');
  const report = err => { setError({ message: err.message, conflicts: err.payload?.conflicts }); setErrors(err.payload?.errors ?? {}); };

  async function save(event) {
    event.preventDefault();
    if (busyRef.current) return;
    const local = {};
    if (!form.customerId) local.customerId = ['Hãy chọn Khách hàng.'];
    const startDate = dmyToIso(form.startDate);
    const endDate = dmyToIso(form.endDate);
    if (!startDate) local.startDate = ['Hãy nhập ngày bắt đầu hợp lệ (DD/MM/YYYY).'];
    if (!endDate) local.endDate = ['Hãy nhập ngày kết thúc hợp lệ (DD/MM/YYYY).'];
    if (startDate && endDate && startDate > endDate) local.startDate = ['Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.'];
    if (!form.lines.length) local.lines = ['Hãy thêm ít nhất một Dòng giá.'];
    const seen = new Set();
    form.lines.forEach((line, i) => {
      if (!line.serviceId || seen.has(line.serviceId)) local[`lines[${i}].serviceId`] = ['Chọn Dịch vụ chưa có trong Bảng giá.'];
      seen.add(line.serviceId);
      if (!/^\d+(\.\d{1,2})?$/.test(line.unitPrice) || Number(line.unitPrice) <= 0) local[`lines[${i}].unitPrice`] = ['Đơn giá lớn hơn 0, tối đa 2 chữ số thập phân.'];
    });
    setErrors(local); setError(null);
    if (Object.keys(local).length) return;
    const payload = new FormData();
    for (const field of ['customerId', 'contractId', 'serviceGroupId', 'note']) if (form[field]) payload.append(field, form[field]);
    payload.append('startDate', startDate);
    payload.append('endDate', endDate);
    form.lines.forEach((line, i) => { for (const field of ['serviceId', 'unitPrice', 'note']) payload.append(`Lines[${i}].${field}`, line[field]); });
    files.forEach(file => payload.append('Files', file));
    const signature = JSON.stringify([form, files.map(f => [f.name, f.size, f.lastModified])]);
    if (replay.current?.signature !== signature) replay.current = { signature, key: crypto.randomUUID() };
    busyRef.current = true; setBusy(true);
    try {
      const saved = await apiFetch('/api/v1/pricelists', { method: 'POST', body: payload, headers: { 'Idempotency-Key': replay.current.key } });
      navigate(`/bang-gia/${saved.id}`, { replace: true });
    } catch (err) { report(err); }
    finally { busyRef.current = false; setBusy(false); }
  }

  async function submit() {
    if (busyRef.current) return;
    busyRef.current = true; setBusy(true); setErrors({}); setError(null);
    try { setDetail(await apiFetch(`/api/v1/pricelists/${id}/submit`, { method: 'POST' })); setConfirm(false); }
    catch (err) { report(err); setConfirm(false); }
    finally { busyRef.current = false; setBusy(false); }
  }

  function errorBanner() {
    return <>{error && <AlertBanner type="error" title={error.message}>
      {error.conflicts?.map(c => <p key={c.id} className="mt-2 text-sm">{c.code} · {c.effectiveFrom.slice(0, 10)} – {c.effectiveTo?.slice(0, 10) ?? 'Không giới hạn'}</p>)}
    </AlertBanner>}{!creating && Object.keys(errors).length > 0 && <AlertBanner type="error" title="Điều kiện gửi duyệt chưa đạt"><ul className="list-disc pl-5">{Object.entries(errors).map(([key, messages]) => <li key={key}>{messages.join(' ')}</li>)}</ul></AlertBanner>}</>;
  }

  if (loading) return <p role="status" className="p-6">Đang tải Bảng giá…</p>;
  return <div className="space-y-6 text-[#0F172A]">
    <div className="flex flex-wrap items-center justify-between gap-4">
      <div><h1 className="text-2xl font-semibold">{creating ? 'Tạo bảng giá' : detail ? `Bảng giá ${detail.code}` : 'Bảng giá'}</h1><p className="text-sm text-[#475569] mt-1">Đơn giá dịch vụ theo Khách hàng và thời gian hiệu lực</p></div>
      {creating || id ? <Button variant="secondary" icon={ArrowLeft} disabled={busy} onClick={() => { if (!creating || window.confirm('Bỏ dữ liệu đang nhập và về danh sách?')) navigate('/bang-gia'); }}>Danh sách bảng giá</Button>
        : !error && <Button icon={Plus} onClick={() => navigate('/bang-gia/tao-moi')}>Tạo bảng giá</Button>}
    </div>
    {errorBanner()}
    {creating && lookup && <form onSubmit={save} noValidate className="space-y-6">
      <fieldset disabled={busy} className="bg-white border border-slate-200 rounded-lg p-6 grid md:grid-cols-2 gap-4">
        <label className="text-sm">Khách hàng *<select aria-label="Khách hàng" aria-invalid={!!errors.customerId} className={`${inputClass} mt-2`} value={form.customerId} onChange={e => setForm(p => ({ ...p, customerId: e.target.value, contractId: '' }))}><option value="">Chọn Khách hàng đang hoạt động</option>{lookup.customers.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select><span className="text-red-700">{fieldError('customerId')}</span></label>
        <label className="text-sm">Hợp đồng (tùy chọn)<select aria-label="Hợp đồng" className={`${inputClass} mt-2`} value={form.contractId} onChange={e => change('contractId', e.target.value)}><option value="">Áp dụng theo Khách hàng</option>{lookup.contracts.filter(c => c.customerId === form.customerId).map(c => <option key={c.id} value={c.id}>{c.code}</option>)}</select><span className="text-red-700">{fieldError('contractId')}</span></label>
        <DateField label="Ngày bắt đầu hiệu lực" required value={form.startDate} onChange={value => change('startDate', value)} error={fieldError('startDate')} />
        <DateField label="Ngày kết thúc hiệu lực" required value={form.endDate} onChange={value => change('endDate', value)} error={fieldError('endDate')} />
        <label className="text-sm">Nhóm dịch vụ (tùy chọn)<select className={`${inputClass} mt-2`} value={form.serviceGroupId} onChange={e => change('serviceGroupId', e.target.value)}><option value="">Tất cả nhóm</option>{lookup.groups.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}</select><span className="text-red-700">{fieldError('serviceGroupId')}</span></label>
      </fieldset>
      <div className="bg-white border border-slate-200 rounded-lg p-6 space-y-4">
        <div className="flex justify-between items-center"><h2 className="font-semibold">Dòng giá</h2><Button variant="secondary" icon={Plus} disabled={busy || form.lines.length >= 200} onClick={() => change('lines', [...form.lines, newLine()])}>Thêm dòng</Button></div>
        {errors.lines && <p className="text-sm text-red-700">{fieldError('lines')}</p>}
        <div className="overflow-x-auto"><table className="w-full text-sm min-w-[720px]"><thead className="bg-slate-50 text-left"><tr><th className="p-3">Dịch vụ *</th><th className="p-3">Đơn vị tính</th><th className="p-3 text-right">Đơn giá *</th><th className="p-3">Ghi chú</th><th className="p-3">Thao tác</th></tr></thead><tbody>
          {form.lines.map((line, i) => <tr key={line.key} className="border-t border-slate-200 align-top">
            <td className="p-2"><select aria-label={`Dịch vụ dòng ${i + 1}`} aria-invalid={!!errors[`lines[${i}].serviceId`]} disabled={busy} className={inputClass} value={line.serviceId} onChange={e => changeLine(i, 'serviceId', e.target.value)}><option value="">Chọn dịch vụ</option>{lookup.services.filter(s => !form.serviceGroupId || s.serviceGroupId === form.serviceGroupId || s.id === line.serviceId).map(s => <option key={s.id} value={s.id}>{s.code} · {s.name}</option>)}</select><p className="text-red-700 mt-1">{fieldError(`lines[${i}].serviceId`)}</p></td>
            <td className="p-3 pt-5">{lookup.services.find(s => s.id === line.serviceId)?.unit ?? '—'}</td>
            <td className="p-2"><InputField label={`Đơn giá dòng ${i + 1}`} className="text-right" tabular disabled={busy} value={line.unitPrice} onChange={e => changeLine(i, 'unitPrice', e.target.value)} error={fieldError(`lines[${i}].unitPrice`)} /></td>
            <td className="p-2"><InputField label={`Ghi chú dòng ${i + 1}`} disabled={busy} value={line.note} onChange={e => changeLine(i, 'note', e.target.value)} error={fieldError(`lines[${i}].note`)} /></td>
            <td className="p-2 pt-7"><Button variant="destructive" icon={Trash2} disabled={busy} aria-label={`Xóa dòng ${i + 1}`} onClick={() => { setErrors(e => Object.fromEntries(Object.entries(e).filter(([k]) => !k.startsWith('lines[')))); change('lines', form.lines.filter((_, n) => n !== i)); }} /></td>
          </tr>)}
        </tbody></table></div>
      </div>
      <fieldset disabled={busy} className="bg-white border border-slate-200 rounded-lg p-6 space-y-4">
        <InputField label="Ghi chú bảng giá" value={form.note} onChange={e => change('note', e.target.value)} error={fieldError('note')} />
        <label className="block text-sm">Tệp đính kèm (tối đa 10 tệp, 10 MB/tệp)<input type="file" multiple accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg" className="block mt-2 text-sm" onChange={e => setFiles(Array.from(e.target.files))} /><span className="text-red-700">{fieldError('files')}</span></label>
      </fieldset>
      <div className="flex justify-end"><Button type="submit" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu nháp'}</Button></div>
    </form>}
    {detail && <>
      <div className="bg-white border border-slate-200 rounded-lg p-6 space-y-4"><div className="flex justify-between gap-4"><h2 className="font-semibold">Thông tin bảng giá · Phiên bản {detail.versionNumber}</h2><span className={`text-sm rounded px-3 py-1 ${badgeClass(detail.status)}`}>{statusNames[detail.status] ?? detail.status}</span></div>
        <dl className="grid md:grid-cols-2 gap-4 text-sm"><div><dt className="text-slate-600">Khách hàng</dt><dd>{detail.customerName}</dd></div><div><dt className="text-slate-600">Hợp đồng</dt><dd>{detail.contractCode ?? 'Áp dụng theo Khách hàng'}</dd></div><div><dt className="text-slate-600">Nhóm dịch vụ</dt><dd>{detail.serviceGroupName ?? 'Tất cả nhóm'}</dd></div><div><dt className="text-slate-600">Thời gian hiệu lực</dt><dd>{isoToDmy(detail.startDate)} – {isoToDmy(detail.endDate)}</dd></div><div><dt className="text-slate-600">Ghi chú</dt><dd>{detail.note || '—'}</dd></div></dl>
        <div className="overflow-x-auto"><table className="w-full text-sm"><thead className="bg-slate-50 text-left"><tr><th className="p-3">Dịch vụ</th><th className="p-3">Đơn vị tính</th><th className="p-3 text-right">Đơn giá</th><th className="p-3">Ghi chú</th></tr></thead><tbody>{detail.lines.map(l => <tr key={l.serviceId} className="border-t"><td className="p-3">{l.serviceCode} · {l.serviceName}</td><td className="p-3">{l.unit}</td><td className="p-3 text-right tabular-nums">{formatPrice(l.unitPrice)}</td><td className="p-3">{l.note || '—'}</td></tr>)}</tbody></table></div>
        {detail.attachments.map(a => <button key={a.id} className="block text-sm text-sky-700 underline" onClick={() => apiDownload(`/api/v1/pricelists/${id}/attachments/${a.id}`, a.fileName).catch(report)}>{a.fileName}</button>)}
        <div className="flex flex-wrap justify-end gap-3">{detail.approvalInstanceId && <Link className="text-sm text-sky-700 underline py-2" to={`/ho-so-cho-duyet/${detail.approvalInstanceId}`}>Xem tiến độ duyệt</Link>}{detail.status === 'Draft' && detail.ownerId === getCurrentUser()?.id && <Button icon={Send} disabled={busy || !lookup?.workflow?.steps?.length} onClick={() => setConfirm(true)}>Gửi duyệt</Button>}</div>
        {detail.status === 'Draft' && !lookup?.workflow?.steps?.length && <AlertBanner type="warning" message="Chưa cấu hình quy trình Bảng giá đang hoạt động. Liên hệ Quản trị hệ thống." />}
      </div>
      <Modal isOpen={confirm} onClose={() => { if (!busy) setConfirm(false); }} title="Gửi bảng giá đi duyệt" footer={<><Button variant="secondary" disabled={busy} onClick={() => setConfirm(false)}>Hủy</Button><Button disabled={busy} onClick={submit}>{busy ? 'Đang gửi…' : 'Xác nhận gửi'}</Button></>}>
        <p className="text-sm">{detail.code} · {lookup?.workflow?.name}</p><ol className="list-decimal pl-5 mt-3 text-sm">{lookup?.workflow?.steps?.map((step, i) => <li key={i}>{step}</li>)}</ol><p className="text-sm mt-4 text-slate-600">Bảng giá sẽ chuyển sang Chờ duyệt và chỉ đọc trong thời gian xử lý.</p>
      </Modal>
    </>}
    {!creating && !id && !error && <div className="bg-white border border-slate-200 rounded-lg overflow-x-auto"><table className="w-full text-sm"><thead className="bg-slate-50 text-left"><tr><th className="p-4">Mã bảng giá</th><th className="p-4">Khách hàng</th><th className="p-4">Phiên bản</th><th className="p-4">Trạng thái</th></tr></thead><tbody>{rows.map(p => <tr key={p.id} className="border-t"><td className="p-4"><Link className="text-sky-700 underline" to={`/bang-gia/${p.id}`}>{p.code}</Link></td><td className="p-4">{p.customerName}</td><td className="p-4">{p.versionNumber}</td><td className="p-4">{statusNames[p.status] ?? p.status}</td></tr>)}</tbody></table>{!rows.length && <p className="p-6 text-sm text-slate-600">Chưa có Bảng giá. Chọn Tạo bảng giá để bắt đầu.</p>}</div>}
  </div>;
}
