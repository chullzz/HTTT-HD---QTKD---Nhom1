import React, { useEffect, useRef, useState } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import { Plus, Trash2, Send, ArrowLeft, Copy, Pencil, FileDown } from 'lucide-react';
import Button from '../components/ui/Button';
import InputField from '../components/ui/InputField';
import DateField, { dmyToIso, isoToDmy } from '../components/ui/DateField';
import Modal from '../components/ui/Modal';
import AlertBanner from '../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { apiFetch, apiDownload } from '../services/api';
import { confirmDialog, showToast } from '../services/feedback';
import useAuthUser from '../hooks/useAuthUser';
import { PERMISSIONS } from '../services/permissions';
import useDevUserId from '../hooks/useDevUserId';
import useInvalidField from '../hooks/useInvalidField';
import { formatMoney, parseMoney } from '../services/priceFormatting';

const inputClass = 'w-full h-10 px-3 border border-[#CBD5E1] rounded bg-white focus:outline-[#0284C7] disabled:bg-slate-100';
const statusNames = { Draft: 'Nháp', PendingApproval: 'Chờ duyệt', Approved: 'Đã duyệt', Active: 'Đang áp dụng', Rejected: 'Từ chối', RevisionRequested: 'Yêu cầu sửa', Superseded: 'Bị thay thế', Expired: 'Hết hiệu lực' };
const EDITABLE_STATUSES = ['Draft', 'RevisionRequested', 'Rejected'];
function appendPriceLine(payload, line, index) {
  for (const field of ['serviceId', 'unitPrice', 'note']) {
    if (line[field]) payload.append(`Lines[${index}].${field}`, field === 'unitPrice' ? parseMoney(line[field]) : line[field]);
  }
}

function validPrice(input) {
  const price = parseMoney(input);
  return price && price.split('.')[0].length <= 16 && /[1-9]/.test(price);
}

const newLine = () => ({ key: crypto.randomUUID(), serviceId: '', unitPrice: '', note: '' });
const badgeClass = status => status === 'PendingApproval' ? 'bg-amber-50 text-amber-800'
  : ['Approved', 'Active'].includes(status) ? 'bg-green-50 text-green-800'
  : status === 'Rejected' ? 'bg-rose-50 text-rose-800'
  : status === 'Superseded' ? 'bg-slate-200 text-slate-700 font-medium'
  : 'bg-slate-100 text-slate-600';

export default function PriceListPage() {
  const { priceListId } = useParams();
  const { pathname } = useLocation();
  const userId = useDevUserId();
  return <PriceListWorkspace key={`${userId}:${priceListId ?? pathname}`} id={priceListId} creating={pathname.endsWith('/tao-moi')} />;
}

function PriceListWorkspace({ id, creating }) {
  const navigate = useNavigate();
  const { search } = useLocation();
  const query = new URLSearchParams(search);
  const { user, can } = useAuthUser();
  const canCreatePriceList = can(PERMISSIONS.PriceListCreate);
  const canSubmitPriceList = can(PERMISSIONS.PriceListSubmit);
  const canUpdatePriceList = can(PERMISSIONS.PriceListUpdate);
  const [rows, setRows] = useState([]);
  const [expiryAlerts, setExpiryAlerts] = useState([]);
  const [detail, setDetail] = useState(null);
  const [lookup, setLookup] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [errors, setErrors] = useState({});
  const [busy, setBusy] = useState(false);
  const busyRef = useRef(false);
  const replay = useRef(null);
  const versionReplay = useRef(null);
  const [confirm, setConfirm] = useState(false);
  const [files, setFiles] = useState([]);
  const [form, setForm] = useState({ customerId: query.get('customerId') ?? '', contractId: query.get('contractId') ?? '', serviceGroupId: '', startDate: '', endDate: '', note: '', lines: [newLine()] });
  const [renewalOpen, setRenewalOpen] = useState(false);
  const [renewalEnd, setRenewalEnd] = useState('');
  const renewalReplay = useRef(null);
  const [versioning, setVersioning] = useState(false);
  const [editing, setEditing] = useState(false);
  const [versionContext, setVersionContext] = useState(null);
  const [versionFiles, setVersionFiles] = useState([]);
  const [versionForm, setVersionForm] = useState({ startDate: '', endDate: '', note: '', addendumId: '', lines: [] });

  useEffect(() => {
    const controller = new AbortController();
    async function load() {
      try {
        if (creating || id) setLookup(await apiFetch('/api/v1/pricelists/lookups', { signal: controller.signal }));
        if (id) setDetail(await apiFetch(`/api/v1/pricelists/${id}`, { signal: controller.signal }));
        else if (!creating) {
          setRows(await apiFetch('/api/v1/pricelists', { signal: controller.signal }));
          setExpiryAlerts(await apiFetch('/api/v1/pricelists/expiry-alerts', { signal: controller.signal }));
        }
      } catch (err) { if (err.name !== 'AbortError') setError({ message: err.status === 403 ? 'Chức năng Bảng giá dành cho Kinh doanh. Người duyệt mở Hồ sơ trong danh sách chờ duyệt.' : err.message }); }
      finally { if (!controller.signal.aborted) setLoading(false); }
    }
    load();
    const timer = !creating && !id ? setInterval(() => {
      apiFetch('/api/v1/pricelists/expiry-alerts', { signal: controller.signal }).then(setExpiryAlerts)
        .catch(err => { if (err.name !== 'AbortError') setError({ message: err.message }); });
    }, 60_000) : null;
    return () => { controller.abort(); clearInterval(timer); };
  }, [creating, id, reloadKey]);

  useEffect(() => {
    if (detail && search === '?renew=1') setRenewalOpen(true);
  }, [detail, search]);

  const change = (field, value) => setForm(previous => ({ ...previous, [field]: value }));
  const changeLine = (index, field, value) => setForm(previous => ({ ...previous, lines: previous.lines.map((line, i) => i === index ? { ...line, [field]: value } : line) }));
  const changeVersionForm = (field, value) => setVersionForm(previous => ({ ...previous, [field]: value }));
  const changeVersionLine = (index, field, value) => setVersionForm(previous => ({ ...previous, lines: previous.lines.map((line, i) => i === index ? { ...line, [field]: value } : line) }));
  const inheritedScope = editing && !!detail?.previousVersionId;
  const selectedContract = lookup?.contracts.find(contract => contract.id === form.contractId);
  const contractStart = selectedContract?.effectiveDate?.slice(0, 10);
  const contractEnd = selectedContract?.expiryDate?.slice(0, 10);
  const trackSubmit = useInvalidField(errors, busy);
  const fieldError = name => errors[name]?.join(' ');
  const reload = () => { setError(null); setLoading(true); setReloadKey(key => key + 1); };
  // Danh sách Bảng giá trùng hiệu lực cần đối chiếu nên ở lại trang; lỗi khác báo bằng toast.
  const report = err => {
    const conflicts = err.payload?.conflicts;
    if (conflicts?.length) setError({ message: err.message, conflicts });
    else showToast({ type: 'error', title: 'Chưa thực hiện được', message: err.message });
    setErrors(err.payload?.errors ?? {});
  };

  async function renew(event) {
    event.preventDefault();
    if (busyRef.current) return;
    const endDate = dmyToIso(renewalEnd);
    if (!detail.endDate || !detail.contractEndDate || !endDate || endDate <= detail.endDate || endDate > detail.contractEndDate) {
      setErrors({ endDate: ['Chọn ngày kết thúc sau hạn Bảng giá cũ và trong thời hạn Hợp đồng.'] });
      return;
    }
    const nextDay = new Date(`${detail.endDate}T00:00:00Z`);
    nextDay.setUTCDate(nextDay.getUTCDate() + 1);
    const payload = new FormData();
    payload.append('isRenewal', 'true');
    payload.append('startDate', nextDay.toISOString().slice(0, 10));
    payload.append('endDate', endDate);
    payload.append('note', `Gia hạn từ ${detail.code}`);
    detail.lines.forEach((line, i) => {
      for (const field of ['serviceId', 'unitPrice', 'note']) if (line[field]) payload.append(`Lines[${i}].${field}`, line[field]);
    });
    if (renewalReplay.current?.endDate !== endDate) renewalReplay.current = { endDate, key: crypto.randomUUID() };
    busyRef.current = true; setBusy(true); setErrors({}); setError(null);
    try {
      const saved = await apiFetch(`/api/v1/pricelists/${id}/versions`, {
        method: 'POST', body: payload, headers: { 'Idempotency-Key': renewalReplay.current.key },
      });
      showToast({ title: 'Đã tạo bản gia hạn ở trạng thái Nháp.' });
      navigate(`/bang-gia/${saved.id}`);
    } catch (err) {
      if (err.status === 409 && err.payload?.draftChildId) navigate(`/bang-gia/${err.payload.draftChildId}`);
      else report(err);
    } finally { busyRef.current = false; setBusy(false); }
  }

  function startEdit() {
    setForm({
      customerId: detail.customerId ?? '',
      contractId: detail.contractId ?? '',
      serviceGroupId: detail.serviceGroupId ?? '',
      startDate: isoToDmy(detail.startDate) || '',
      endDate: isoToDmy(detail.endDate) || '',
      note: detail.note ?? '',
      lines: detail.lines.map(l => ({ key: crypto.randomUUID(), serviceId: l.serviceId, unitPrice: l.unitPrice, note: l.note ?? '' })),
    });
    setErrors({}); setError(null); setEditing(true);
  }

  async function startCreateVersion() {
    if (busyRef.current) return;
    busyRef.current = true; setBusy(true); setErrors({}); setError(null);
    try {
      const ctx = await apiFetch(`/api/v1/pricelists/${id}/new-version-context`);
      setVersionContext(ctx);
      setVersionForm({
        startDate: '',
        endDate: isoToDmy(detail.endDate) || '',
        note: '',
        addendumId: '',
        lines: (detail.lines || []).map(l => ({
          key: crypto.randomUUID(),
          serviceId: l.serviceId,
          oldUnitPrice: l.unitPrice,
          unitPrice: l.unitPrice,
          note: l.note || '',
        })),
      });
      setVersionFiles([]);
      setVersioning(true);
    } catch (err) {
      if (err.status === 409 && err.payload?.draftChildId) {
        if (await confirmDialog({
          title: 'Mở phiên bản đang xử lý?',
          message: 'Bảng giá này đã có phiên bản mới đang chờ xử lý. Mở phiên bản đó để tiếp tục?',
          confirmLabel: 'Mở phiên bản',
        })) {
          navigate(`/bang-gia/${err.payload.draftChildId}`);
          return;
        }
      }
      report(err);
    } finally {
      busyRef.current = false; setBusy(false);
    }
  }

  async function saveVersion(event) {
    event.preventDefault();
    if (busyRef.current) return;
    const local = {};
    const startDate = dmyToIso(versionForm.startDate);
    const endDate = dmyToIso(versionForm.endDate);
    if (!startDate) local.startDate = ['Hãy nhập ngày bắt đầu hợp lệ (DD/MM/YYYY).'];
    if (!endDate) local.endDate = ['Hãy nhập ngày kết thúc hợp lệ (DD/MM/YYYY).'];
    if (startDate && endDate && startDate > endDate) local.startDate = ['Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.'];
    if (startDate && detail?.startDate && startDate <= detail.startDate) {
      local.startDate = [`Ngày bắt đầu của phiên bản mới (${versionForm.startDate}) phải sau ngày bắt đầu của phiên bản hiện hành (${isoToDmy(detail.startDate)}).`];
    }
    if (!versionForm.lines.length) local.lines = ['Hãy thêm ít nhất một Dòng giá.'];
    const seen = new Set();
    versionForm.lines.forEach((line, i) => {
      if (!line.serviceId || seen.has(line.serviceId)) local[`lines[${i}].serviceId`] = ['Chọn Dịch vụ chưa có trong Bảng giá.'];
      seen.add(line.serviceId);
      if (!validPrice(line.unitPrice)) local[`lines[${i}].unitPrice`] = ['Đơn giá lớn hơn 0, tối đa 16 chữ số nguyên và 2 chữ số thập phân.'];
    });
    setErrors(local); setError(null);
    if (Object.keys(local).length) return;

    const payload = new FormData();
    payload.append('startDate', startDate);
    payload.append('endDate', endDate);
    if (versionForm.note) payload.append('note', versionForm.note);
    if (versionForm.addendumId) payload.append('addendumId', versionForm.addendumId);
    versionForm.lines.forEach((line, i) => appendPriceLine(payload, line, i));
    versionFiles.forEach(file => payload.append('Files', file));

    const signature = JSON.stringify([versionForm, versionFiles.map(f => [f.name, f.size, f.lastModified])]);
    if (versionReplay.current?.signature !== signature) versionReplay.current = { signature, key: crypto.randomUUID() };
    busyRef.current = true; setBusy(true);
    try {
      const saved = await apiFetch(`/api/v1/pricelists/${id}/versions`, {
        method: 'POST',
        body: payload,
        headers: { 'Idempotency-Key': versionReplay.current.key },
      });
      setVersioning(false);
      showToast({ title: 'Đã lưu nháp phiên bản mới.' });
      navigate(`/bang-gia/${saved.id}`);
    } catch (err) {
      report(err);
    } finally {
      busyRef.current = false; setBusy(false);
    }
  }

  async function save(event) {
    event.preventDefault();
    if (busyRef.current) return;
    const local = {};
    if (!form.customerId) local.customerId = ['Hãy chọn Khách hàng.'];
    if (!form.contractId) local.contractId = ['Hãy chọn Hợp đồng.'];
    const startDate = dmyToIso(form.startDate);
    const endDate = dmyToIso(form.endDate);
    if (!startDate) local.startDate = ['Hãy nhập ngày bắt đầu hợp lệ (DD/MM/YYYY).'];
    if (!endDate) local.endDate = ['Hãy nhập ngày kết thúc hợp lệ (DD/MM/YYYY).'];
    if (startDate && endDate && startDate > endDate) local.startDate = ['Ngày bắt đầu phải trước hoặc trùng ngày kết thúc.'];
    if (startDate && contractStart && startDate < contractStart) local.startDate = ['Ngày bắt đầu phải trong thời hạn Hợp đồng.'];
    if (endDate && contractEnd && endDate > contractEnd) local.endDate = ['Ngày kết thúc phải trong thời hạn Hợp đồng.'];
    if (!form.lines.length) local.lines = ['Hãy thêm ít nhất một Dòng giá.'];
    const seen = new Set();
    form.lines.forEach((line, i) => {
      if (!line.serviceId || seen.has(line.serviceId)) local[`lines[${i}].serviceId`] = ['Chọn Dịch vụ chưa có trong Bảng giá.'];
      seen.add(line.serviceId);
      if (!validPrice(line.unitPrice)) local[`lines[${i}].unitPrice`] = ['Đơn giá lớn hơn 0, tối đa 16 chữ số nguyên và 2 chữ số thập phân.'];
    });
    setErrors(local); setError(null);
    if (Object.keys(local).length) return;
    if (editing) return saveEdit(startDate, endDate);
    const payload = new FormData();
    for (const field of ['customerId', 'contractId', 'serviceGroupId', 'note']) if (form[field]) payload.append(field, form[field]);
    payload.append('startDate', startDate);
    payload.append('endDate', endDate);
    form.lines.forEach((line, i) => appendPriceLine(payload, line, i));
    files.forEach(file => payload.append('Files', file));
    const signature = JSON.stringify([form, files.map(f => [f.name, f.size, f.lastModified])]);
    if (replay.current?.signature !== signature) replay.current = { signature, key: crypto.randomUUID() };
    busyRef.current = true; setBusy(true);
    try {
      const saved = await apiFetch('/api/v1/pricelists', { method: 'POST', body: payload, headers: { 'Idempotency-Key': replay.current.key } });
      showToast({ title: 'Đã lưu nháp bảng giá.' });
      navigate(`/bang-gia/${saved.id}`, { replace: true });
    } catch (err) { report(err); }
    finally { busyRef.current = false; setBusy(false); }
  }

  async function saveEdit(startDate, endDate) {
    busyRef.current = true; setBusy(true);
    try {
      const body = JSON.stringify({
        version: detail.version,
        customerId: form.customerId || null,
        contractId: form.contractId || null,
        serviceGroupId: form.serviceGroupId || null,
        startDate,
        endDate,
        note: form.note || null,
        lines: form.lines.map(l => ({ serviceId: l.serviceId, unitPrice: parseMoney(l.unitPrice), note: l.note || null })),
      });
      setDetail(await apiFetch(`/api/v1/pricelists/${id}`, { method: 'PUT', body }));
      setEditing(false);
      showToast({ title: 'Đã lưu thay đổi', message: 'Bảng giá ở trạng thái Nháp, có thể Gửi duyệt.' });
    } catch (err) {
      report(err);
      // A6: người khác đã cập nhật Bảng giá, tải lại dữ liệu mới nhất.
      if (err.status === 409 && !err.payload?.conflicts) {
        setEditing(false);
        apiFetch(`/api/v1/pricelists/${id}`).then(setDetail).catch(report);
      }
    } finally { busyRef.current = false; setBusy(false); }
  }

  async function submit() {
    if (busyRef.current) return;
    busyRef.current = true; setBusy(true); setErrors({}); setError(null);
    try { setDetail(await apiFetch(`/api/v1/pricelists/${id}/submit`, { method: 'POST' })); setConfirm(false); showToast({ title: 'Đã gửi duyệt bảng giá.' }); }
    catch (err) { report(err); setConfirm(false); }
    finally { busyRef.current = false; setBusy(false); }
  }

  function errorBanner() {
    return <>{error && !error.conflicts && <div className="bg-white border border-slate-200 rounded-lg"><ErrorState message={error.message} onRetry={reload} /></div>}
    {error?.conflicts && <AlertBanner type="error" title={error.message}>
      {error.conflicts.map(c => <p key={c.id} className="mt-2 text-sm">{c.code} · {isoToDmy(c.effectiveFrom)} – {isoToDmy(c.effectiveTo) || 'Không giới hạn'}</p>)}
    </AlertBanner>}{!creating && !versioning && !editing && Object.keys(errors).length > 0 && <AlertBanner type="error" title="Điều kiện gửi duyệt chưa đạt"><ul className="list-disc pl-5">{Object.entries(errors).map(([key, messages]) => <li key={key}>{messages.join(' ')}</li>)}</ul></AlertBanner>}</>;
  }

  if (loading) return <LoadingState message="Đang tải Bảng giá…" />;
  return <div className="space-y-6 text-[#0F172A]">
    <div className="flex flex-wrap items-center justify-between gap-4">
      <div>
        <h1 className="text-2xl font-semibold">
          {creating ? 'Tạo bảng giá' : editing ? `Chỉnh sửa bảng giá ${detail.code}` : versioning ? `Tạo phiên bản mới · Phiên bản ${versionContext?.nextVersionNumber ?? ((detail?.versionNumber || 1) + 1)}` : detail ? `Bảng giá ${detail.code}` : 'Bảng giá'}
        </h1>
        <p className="text-sm text-[#475569] mt-1">
          {versioning ? `Kế thừa phạm vi từ ${detail?.code} (v${detail?.versionNumber}), điều chỉnh đơn giá và bảo toàn lịch sử bảng giá cũ` : 'Đơn giá dịch vụ theo Khách hàng và thời gian hiệu lực'}
        </p>
      </div>
      {creating || id ? <Button variant="secondary" icon={ArrowLeft} disabled={busy} onClick={async () => {
        if (versioning || editing) { setVersioning(false); setEditing(false); setErrors({}); setError(null); return; }
        if (!creating || await confirmDialog({ title: 'Bỏ dữ liệu đang nhập?', message: 'Dữ liệu chưa lưu sẽ mất khi về danh sách bảng giá.', confirmLabel: 'Bỏ và về danh sách', cancelLabel: 'Tiếp tục nhập', destructive: true })) navigate('/bang-gia');
      }}>
        {versioning ? 'Hủy tạo phiên bản' : editing ? 'Hủy chỉnh sửa' : 'Danh sách bảng giá'}
      </Button>
        : !error && canCreatePriceList && <Button icon={Plus} onClick={() => navigate('/bang-gia/tao-moi')}>Tạo bảng giá</Button>}
    </div>
    {errorBanner()}

    {!creating && !id && expiryAlerts.length > 0 && <section aria-label="Thông báo Bảng giá hết hạn" className="space-y-3">
      <h2 className="font-semibold">Bảng giá cần gia hạn</h2>
      {expiryAlerts.map(alert => <article key={alert.id} aria-label={alert.code}><AlertBanner type="warning"
        title={`${alert.code} · ${alert.customerName}`}
        message={`${alert.daysRemaining < 0 ? 'Đã hết hạn' : `Còn ${alert.daysRemaining} ngày`} (${isoToDmy(alert.endDate)}). Hợp đồng ${alert.contractCode} còn hạn đến ${isoToDmy(alert.contractEndDate)}. Chưa có giá đã duyệt tiếp nối đầy đủ các dịch vụ.`}>
        <div className="flex gap-4 mt-3 text-sm underline">
          {canCreatePriceList && <Link to={`/bang-gia/${alert.pendingVersionId ?? alert.id}${alert.pendingVersionId ? '' : '?renew=1'}`}>
            {alert.pendingVersionId ? 'Mở phiên bản đang xử lý' : 'Gia hạn bảng giá'}
          </Link>}
          {canCreatePriceList && <Link to={`/bang-gia/tao-moi?contractId=${alert.contractId}&customerId=${alert.customerId}`}>Tạo bảng giá mới cho Hợp đồng</Link>}
        </div>
      </AlertBanner></article>)}
    </section>}

    {/* Form tạo mới Bảng giá (phiên bản 1), dùng lại khi chỉnh sửa Bảng giá chưa duyệt (UC-30) */}
    {(creating || editing) && lookup && <form onSubmitCapture={trackSubmit} onSubmit={save} noValidate className="space-y-6">
      {editing && (detail.status === 'Rejected' || detail.status === 'RevisionRequested') && detail.approvalInstanceId && (
        <AlertBanner type="warning" title={`Bảng giá ${statusNames[detail.status]}. Hãy sửa theo góp ý của người duyệt.`}
          message={detail.lastDecisionReason ? `Lý do: ${detail.lastDecisionReason}` : undefined}>
          <Link className="text-sm underline" to={`/ho-so-cho-duyet/${detail.approvalInstanceId}`}>Xem tiến độ duyệt</Link>
        </AlertBanner>
      )}
      <fieldset disabled={busy} className="bg-white border border-slate-200 rounded-lg p-6 grid md:grid-cols-2 gap-4">
        <label className="text-sm">Khách hàng *<select aria-label="Khách hàng" aria-invalid={!!errors.customerId} disabled={inheritedScope} className={`${inputClass} mt-2`} value={form.customerId} onChange={e => setForm(p => ({ ...p, customerId: e.target.value, contractId: '' }))}><option value="">Chọn Khách hàng đang hoạt động</option>{lookup.customers.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}</select><span className="text-red-700">{fieldError('customerId')}</span></label>
        <label className="text-sm">Hợp đồng *<select aria-label="Hợp đồng" aria-invalid={!!errors.contractId} disabled={inheritedScope} className={`${inputClass} mt-2`} value={form.contractId} onChange={e => change('contractId', e.target.value)}><option value="">Chọn Hợp đồng đã duyệt</option>{lookup.contracts.filter(c => c.customerId === form.customerId).map(c => <option key={c.id} value={c.id}>{c.code}</option>)}</select><span className="text-red-700">{fieldError('contractId')}</span></label>
        {selectedContract && <p className="md:col-span-2 text-sm text-slate-600">Thời hạn Hợp đồng: {isoToDmy(contractStart)} – {isoToDmy(contractEnd)}</p>}
        <DateField label="Ngày bắt đầu hiệu lực" required min={contractStart} max={contractEnd} value={form.startDate} onChange={value => change('startDate', value)} error={fieldError('startDate')} />
        <DateField label="Ngày kết thúc hiệu lực" required min={contractStart} max={contractEnd} value={form.endDate} onChange={value => change('endDate', value)} error={fieldError('endDate')} />
        <label className="text-sm">Nhóm dịch vụ (tùy chọn)<select disabled={inheritedScope} className={`${inputClass} mt-2`} value={form.serviceGroupId} onChange={e => change('serviceGroupId', e.target.value)}><option value="">Tất cả nhóm</option>{lookup.groups.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}</select><span className="text-red-700">{fieldError('serviceGroupId')}</span></label>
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
        {!editing && <label className="block text-sm">Tệp đính kèm (tối đa 10 tệp, 10 MB/tệp)<input type="file" aria-invalid={!!errors.files} multiple accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg" className="block mt-2 text-sm" onChange={e => setFiles(Array.from(e.target.files))} /><span className="text-red-700">{fieldError('files')}</span></label>}
      </fieldset>
      <div className="flex justify-end"><Button type="submit" disabled={busy}>{busy ? 'Đang lưu…' : editing ? 'Lưu thay đổi' : 'Lưu nháp'}</Button></div>
    </form>}

    {/* Form tạo phiên bản mới từ bảng giá Approved/Active (TASK-33) */}
    {versioning && detail && lookup && <form onSubmitCapture={trackSubmit} onSubmit={saveVersion} noValidate className="space-y-6">
      <div className="bg-slate-50 border border-slate-200 rounded-lg p-4 text-sm space-y-1">
        <p className="font-semibold text-slate-800">Kế thừa từ bảng giá gốc: {detail.code} · Phiên bản {detail.versionNumber} ({statusNames[detail.status] ?? detail.status})</p>
        <p className="text-slate-600">Khách hàng: <strong>{detail.customerName}</strong> · Hợp đồng: <strong>{detail.contractCode ?? 'Áp dụng theo Khách hàng'}</strong> · Nhóm dịch vụ: <strong>{detail.serviceGroupName ?? 'Tất cả nhóm'}</strong></p>
        <p className="text-slate-600">Thời gian hiệu lực hiện hành: <strong>{isoToDmy(detail.startDate)} – {isoToDmy(detail.endDate)}</strong></p>
      </div>

      <fieldset disabled={busy} className="bg-white border border-slate-200 rounded-lg p-6 grid md:grid-cols-2 gap-4">
        {versionContext?.availableAddenda?.length > 0 && (
          <label className="text-sm md:col-span-2">
            Phụ lục hợp đồng thay đổi đơn giá (tùy chọn)
            <select
              aria-label="Phụ lục hợp đồng"
              aria-invalid={!!errors.addendumId}
              className={`${inputClass} mt-2`}
              value={versionForm.addendumId}
              onChange={e => {
                const addId = e.target.value;
                changeVersionForm('addendumId', addId);
                const chosen = versionContext.availableAddenda.find(a => a.id === addId);
                if (chosen?.effectiveDate) changeVersionForm('startDate', isoToDmy(chosen.effectiveDate));
              }}
            >
              <option value="">Không gắn phụ lục</option>
              {versionContext.availableAddenda.map(a => (
                <option key={a.id} value={a.id}>{a.code} · {a.name} {a.effectiveDate ? `(Hiệu lực: ${isoToDmy(a.effectiveDate)})` : ''}</option>
              ))}
            </select>
            <span className="text-red-700">{fieldError('addendumId')}</span>
          </label>
        )}
        <DateField
          label={`Ngày bắt đầu hiệu lực * (sau ${isoToDmy(detail.startDate)})`}
          required
          min={detail.contractStartDate}
          max={detail.contractEndDate}
          value={versionForm.startDate}
          onChange={value => changeVersionForm('startDate', value)}
          error={fieldError('startDate')}
        />
        <DateField
          label="Ngày kết thúc hiệu lực *"
          required
          min={detail.contractStartDate}
          max={detail.contractEndDate}
          value={versionForm.endDate}
          onChange={value => changeVersionForm('endDate', value)}
          error={fieldError('endDate')}
        />
      </fieldset>

      <div className="bg-white border border-slate-200 rounded-lg p-6 space-y-4">
        <div className="flex justify-between items-center">
          <div>
            <h2 className="font-semibold">Dòng giá phiên bản mới</h2>
            <p className="text-xs text-slate-500 mt-1">Đơn giá cũ được giữ làm tham chiếu; chỉnh sửa đơn giá mới theo nhu cầu hoặc phụ lục</p>
          </div>
          <Button variant="secondary" icon={Plus} disabled={busy || versionForm.lines.length >= 200} onClick={() => changeVersionForm('lines', [...versionForm.lines, newLine()])}>
            Thêm dòng
          </Button>
        </div>
        {errors.lines && <p className="text-sm text-red-700">{fieldError('lines')}</p>}
        <div className="overflow-x-auto">
          <table className="w-full text-sm min-w-[780px]">
            <thead className="bg-slate-50 text-left">
              <tr>
                <th className="p-3">Dịch vụ *</th>
                <th className="p-3">ĐVT</th>
                <th className="p-3 text-right">Đơn giá cũ</th>
                <th className="p-3 text-right">Đơn giá mới *</th>
                <th className="p-3">Ghi chú</th>
                <th className="p-3">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {versionForm.lines.map((line, i) => {
                const service = lookup.services.find(s => s.id === line.serviceId);
                const isChanged = line.oldUnitPrice && formatMoney(line.oldUnitPrice) !== formatMoney(parseMoney(line.unitPrice));
                return (
                  <tr key={line.key} className="border-t border-slate-200 align-top">
                    <td className="p-2">
                      <select
                        aria-label={`Dịch vụ dòng ${i + 1}`}
                        aria-invalid={!!errors[`lines[${i}].serviceId`]}
                        disabled={busy}
                        className={inputClass}
                        value={line.serviceId}
                        onChange={e => changeVersionLine(i, 'serviceId', e.target.value)}
                      >
                        <option value="">Chọn dịch vụ</option>
                        {lookup.services
                          .filter(s => !detail.serviceGroupId || s.serviceGroupId === detail.serviceGroupId || s.id === line.serviceId)
                          .map(s => <option key={s.id} value={s.id}>{s.code} · {s.name}</option>)}
                      </select>
                      <p className="text-red-700 mt-1">{fieldError(`lines[${i}].serviceId`)}</p>
                    </td>
                    <td className="p-3 pt-5">{service?.unit ?? '—'}</td>
                    <td className="p-3 pt-5 text-right tabular-nums text-slate-500 font-medium">
                      {line.oldUnitPrice ? formatMoney(line.oldUnitPrice) : '—'}
                    </td>
                    <td className="p-2">
                      <InputField
                        label={`Đơn giá dòng ${i + 1}`}
                        className={`text-right ${isChanged ? 'border-sky-500 ring-1 ring-sky-500 font-semibold' : ''}`}
                        tabular
                        disabled={busy}
                        value={line.unitPrice}
                        onChange={e => changeVersionLine(i, 'unitPrice', e.target.value)}
                        error={fieldError(`lines[${i}].unitPrice`)}
                      />
                    </td>
                    <td className="p-2">
                      <InputField
                        label={`Ghi chú dòng ${i + 1}`}
                        disabled={busy}
                        value={line.note}
                        onChange={e => changeVersionLine(i, 'note', e.target.value)}
                        error={fieldError(`lines[${i}].note`)}
                      />
                    </td>
                    <td className="p-2 pt-7">
                      <Button
                        variant="destructive"
                        icon={Trash2}
                        disabled={busy}
                        aria-label={`Xóa dòng ${i + 1}`}
                        onClick={() => {
                          setErrors(e => Object.fromEntries(Object.entries(e).filter(([k]) => !k.startsWith('lines['))));
                          changeVersionForm('lines', versionForm.lines.filter((_, n) => n !== i));
                        }}
                      />
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </div>

      <fieldset disabled={busy} className="bg-white border border-slate-200 rounded-lg p-6 space-y-4">
        <InputField
          label="Lý do thay đổi / Ghi chú phiên bản mới"
          value={versionForm.note}
          onChange={e => changeVersionForm('note', e.target.value)}
          error={fieldError('note')}
        />
        <label className="block text-sm">
          Tệp đính kèm (tối đa 10 tệp, 10 MB/tệp)
          <input
            type="file"
            aria-invalid={!!errors.files}
            multiple
            accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
            className="block mt-2 text-sm"
            onChange={e => setVersionFiles(Array.from(e.target.files))}
          />
          <span className="text-red-700">{fieldError('files')}</span>
        </label>
      </fieldset>

      <div className="flex justify-end gap-3">
        <Button variant="secondary" disabled={busy} onClick={() => { setVersioning(false); setErrors({}); setError(null); }}>
          Hủy
        </Button>
        <Button type="submit" disabled={busy}>
          {busy ? 'Đang lưu…' : 'Lưu nháp phiên bản mới'}
        </Button>
      </div>
    </form>}

    {/* Chi tiết Bảng giá */}
    {detail && !versioning && !editing && <>
      {(detail.status === 'Rejected' || detail.status === 'RevisionRequested') && (
        <AlertBanner type="warning" title={`Bảng giá ${statusNames[detail.status]}.`}
          message={detail.lastDecisionReason ? `Lý do của người duyệt: ${detail.lastDecisionReason}` : undefined} />
      )}
      {detail.previousVersionId && (
        <div className="bg-sky-50 border border-sky-200 text-sky-900 rounded-lg p-4 flex flex-wrap items-center justify-between gap-3 text-sm">
          <div>
            <span className="font-semibold">Phiên bản {detail.versionNumber}</span> kế thừa từ bảng giá <strong>{detail.previousVersionCode || 'phiên bản trước'}</strong> (v{detail.previousVersionNumber ?? (detail.versionNumber - 1)}).
            {detail.addendumCode && <span> Áp dụng theo Phụ lục <strong>{detail.addendumCode}</strong>.</span>}
          </div>
          <Link className="font-medium text-sky-700 underline hover:text-sky-900" to={`/bang-gia/${detail.previousVersionId}`}>
            Xem bảng giá gốc (v{detail.previousVersionNumber ?? (detail.versionNumber - 1)})
          </Link>
        </div>
      )}

      <div className="bg-white border border-slate-200 rounded-lg p-6 space-y-4">
        <div className="flex justify-between gap-4">
          <h2 className="font-semibold text-lg">Thông tin bảng giá · Phiên bản {detail.versionNumber}</h2>
          <span className={`text-sm rounded px-3 py-1 ${badgeClass(detail.status)}`}>{statusNames[detail.status] ?? detail.status}</span>
        </div>
        <dl className="grid md:grid-cols-2 gap-4 text-sm">
          <div><dt className="text-slate-600">Khách hàng</dt><dd className="font-medium">{detail.customerName}</dd></div>
          <div><dt className="text-slate-600">Hợp đồng</dt><dd className="font-medium">{detail.contractCode ?? 'Áp dụng theo Khách hàng'}</dd></div>
          <div><dt className="text-slate-600">Nhóm dịch vụ</dt><dd className="font-medium">{detail.serviceGroupName ?? 'Tất cả nhóm'}</dd></div>
          <div><dt className="text-slate-600">Thời gian hiệu lực</dt><dd className="font-medium">{isoToDmy(detail.startDate)} – {isoToDmy(detail.endDate)}</dd></div>
          {detail.addendumCode && <div><dt className="text-slate-600">Phụ lục liên kết</dt><dd className="font-medium">{detail.addendumCode}</dd></div>}
          <div><dt className="text-slate-600">Ghi chú</dt><dd>{detail.note || '—'}</dd></div>
        </dl>

        <div className="overflow-x-auto">
          <table className="w-full text-sm">
            <thead className="bg-slate-50 text-left">
              <tr>
                <th className="p-3">Dịch vụ</th>
                <th className="p-3">Đơn vị tính</th>
                {detail.previousVersionId && <th className="p-3 text-right">Đơn giá cũ (v{detail.previousVersionNumber ?? (detail.versionNumber - 1)})</th>}
                <th className="p-3 text-right">Đơn giá</th>
                <th className="p-3">Ghi chú</th>
              </tr>
            </thead>
            <tbody>
              {detail.lines.map(l => {
                const isChanged = l.previousUnitPrice && l.previousUnitPrice !== l.unitPrice;
                return (
                  <tr key={l.serviceId} className="border-t">
                    <td className="p-3">{l.serviceCode} · {l.serviceName}</td>
                    <td className="p-3">{l.unit}</td>
                    {detail.previousVersionId && (
                      <td className="p-3 text-right tabular-nums text-slate-500 font-mono">
                        {l.previousUnitPrice ? formatMoney(l.previousUnitPrice) : '—'}
                      </td>
                    )}
                    <td className="p-3 text-right tabular-nums font-mono font-medium">
                      {formatMoney(l.unitPrice)}
                      {isChanged && <span className="ml-2 text-xs text-sky-700 bg-sky-50 px-1.5 py-0.5 rounded border border-sky-200">Đã đổi giá</span>}
                    </td>
                    <td className="p-3">{l.note || '—'}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>

        {detail.attachments.map(a => (
          <button key={a.id} className="block text-sm text-sky-700 underline" onClick={() => apiDownload(`/api/v1/pricelists/${id}/attachments/${a.id}`, a.fileName).catch(report)}>
            {a.fileName}
          </button>
        ))}

        <div className="flex flex-wrap justify-end gap-3 pt-4 border-t border-slate-100">
          {detail.approvalInstanceId && (
            <Link className="text-sm text-sky-700 underline py-2 mr-auto" to={`/ho-so-cho-duyet/${detail.approvalInstanceId}`}>
              Xem tiến độ duyệt
            </Link>
          )}
          {/* Xuất PDF Bảng giá đang áp dụng để gửi khách hàng (PB-50, UC-49) */}
          {detail.status === 'Active' && (
            <Button icon={FileDown} disabled={busy} onClick={() => apiDownload(`/api/v1/pricelists/${id}/export-pdf`, `BangGia_${detail.code}_v${detail.versionNumber}.pdf`).catch(report)}>
              Xuất PDF
            </Button>
          )}
          {/* Nút Tạo phiên bản mới khi bảng giá Đã duyệt hoặc Đang áp dụng (PB-33, UC-31) */}
          {canCreatePriceList && ['Approved', 'Active', 'Expired'].includes(detail.status) && (
            <Button icon={Copy} disabled={busy} onClick={startCreateVersion}>
              Tạo phiên bản mới
            </Button>
          )}
          {canCreatePriceList && ['Approved', 'Active', 'Expired'].includes(detail.status) && detail.endDate && detail.contractEndDate > detail.endDate && (
            <Button variant="secondary" disabled={busy} onClick={() => { setErrors({}); setRenewalOpen(true); }}>Gia hạn bảng giá</Button>
          )}
          {canUpdatePriceList && EDITABLE_STATUSES.includes(detail.status) && detail.ownerId === user?.id && detail.usedByPaymentSheet && (
            <p className="text-sm text-slate-600 py-2">Bảng giá đã dùng để lập Bảng thanh toán nên không sửa được.</p>
          )}
          {canUpdatePriceList && EDITABLE_STATUSES.includes(detail.status) && detail.ownerId === user?.id && !detail.usedByPaymentSheet && (detail.status !== 'Rejected' || detail.allowsResubmitAfterRejection === true) && (
            <Button variant="secondary" icon={Pencil} disabled={busy || !lookup} onClick={startEdit}>
              Chỉnh sửa
            </Button>
          )}
          {canSubmitPriceList && detail.status === 'Draft' && detail.ownerId === user?.id && (
            <Button icon={Send} disabled={busy || !lookup?.workflow?.steps?.length} onClick={() => setConfirm(true)}>
              Gửi duyệt
            </Button>
          )}
        </div>
        {detail.status === 'Draft' && !lookup?.workflow?.steps?.length && (
          <AlertBanner type="warning" message="Chưa cấu hình quy trình Bảng giá đang hoạt động. Liên hệ Quản trị hệ thống." />
        )}
      </div>

      <Modal isOpen={confirm} onClose={() => { if (!busy) setConfirm(false); }} title="Gửi bảng giá đi duyệt" footer={<><Button variant="secondary" disabled={busy} onClick={() => setConfirm(false)}>Hủy</Button><Button disabled={busy} onClick={submit}>{busy ? 'Đang gửi…' : 'Xác nhận gửi'}</Button></>}>
        <p className="text-sm">{detail.code} · {lookup?.workflow?.name}</p>
        <ol className="list-decimal pl-5 mt-3 text-sm">{lookup?.workflow?.steps?.map((step, i) => <li key={i}>{step}</li>)}</ol>
        <p className="text-sm mt-4 text-slate-600">Bảng giá sẽ chuyển sang Chờ duyệt và chỉ đọc trong thời gian xử lý.</p>
      </Modal>
      <Modal isOpen={renewalOpen} onClose={() => { if (!busy) setRenewalOpen(false); }} title="Gia hạn bảng giá">
        <form onSubmitCapture={trackSubmit} onSubmit={renew} className="space-y-4">
          <p className="text-sm">Giữ nguyên đơn giá và tạo phiên bản Nháp kế tiếp để gửi Ban Giám đốc duyệt. Hợp đồng còn hạn đến {isoToDmy(detail.contractEndDate)}.</p>
          <DateField label="Ngày kết thúc mới" required max={detail.contractEndDate} value={renewalEnd} onChange={setRenewalEnd} error={fieldError('endDate')} disabled={busy} />
          {Object.entries(errors).filter(([key]) => key !== 'endDate').map(([key, messages]) => <p key={key} className="text-sm text-red-700">{messages.join(' ')}</p>)}
          <div className="flex justify-end gap-3"><Button variant="secondary" disabled={busy} onClick={() => setRenewalOpen(false)}>Hủy</Button><Button type="submit" disabled={busy}>Tạo bản gia hạn</Button></div>
        </form>
      </Modal>
    </>}

    {/* Danh sách bảng giá */}
    {!creating && !id && !error && <div className="bg-white border border-slate-200 rounded-lg overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="bg-slate-50 text-left">
          <tr>
            <th className="p-4">Mã bảng giá</th>
            <th className="p-4">Khách hàng</th>
            <th className="p-4">Phiên bản</th>
            <th className="p-4">Thời gian hiệu lực</th>
            <th className="p-4">Trạng thái</th>
          </tr>
        </thead>
        <tbody>
          {rows.map(p => (
            <tr key={p.id} className="border-t">
              <td className="p-4"><Link className="text-sky-700 underline font-medium" to={`/bang-gia/${p.id}`}>{p.code}</Link></td>
              <td className="p-4">{p.customerName}</td>
              <td className="p-4 font-mono font-medium">v{p.versionNumber}</td>
              <td className="p-4 text-slate-600">{isoToDmy(p.effectiveFrom?.slice(0, 10))} – {isoToDmy(p.effectiveTo?.slice(0, 10))}</td>
              <td className="p-4"><span className={`text-xs rounded px-2.5 py-1 ${badgeClass(p.status)}`}>{statusNames[p.status] ?? p.status}</span></td>
            </tr>
          ))}
        </tbody>
      </table>
      {!rows.length && <EmptyState title="Chưa có bảng giá nào" hint={canCreatePriceList ? 'Chọn Tạo bảng giá để bắt đầu.' : undefined} />}
    </div>}
  </div>;
}
