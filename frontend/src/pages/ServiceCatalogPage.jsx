import React, { useCallback, useEffect, useState } from 'react';
import { Plus, RefreshCw } from 'lucide-react';
import Button from '../components/ui/Button';
import Modal from '../components/ui/Modal';
import AlertBanner from '../components/ui/AlertBanner';
import { apiFetch } from '../services/api';
import useAuthUser from '../hooks/useAuthUser';
import useDevUserId from '../hooks/useDevUserId';
import { PERMISSIONS } from '../services/permissions';

const tabs = [ ['services', 'Dịch vụ'], ['units-of-measure', 'Đơn vị tính'], ['tax-rates', 'Thuế suất'] ];
const inputClass = 'mt-1 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-[#0F172A] disabled:bg-[#F1F5F9] disabled:text-[#475569] focus:outline-[#0284C7]';
const percent = value => new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 2 }).format(value * 100);

export default function ServiceCatalogPage() {
  const userId = useDevUserId();
  // Bỏ toàn bộ form và dữ liệu cũ khi đổi người dùng.
  return <CatalogWorkspace key={userId ?? 'anonymous'} />;
}

function CatalogWorkspace() {
  const { can } = useAuthUser();
  const canManageCatalog = can(PERMISSIONS.ServiceCatalogManage);
  const [tab, setTab] = useState('services');
  const [data, setData] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [notice, setNotice] = useState('');
  const [q, setQ] = useState('');
  const [group, setGroup] = useState('');
  const [status, setStatus] = useState('');
  const [editor, setEditor] = useState(null);
  const [form, setForm] = useState({});
  const [errors, setErrors] = useState({});
  const [formError, setFormError] = useState('');
  const [busy, setBusy] = useState(false);
  const [action, setAction] = useState(null);

  const load = useCallback(async (signal) => {
    setLoading(true);
    setError(null);
    try {
      const [services, units, taxes, groups] = await Promise.all(
        ['services', 'units-of-measure', 'tax-rates', 'service-groups'].map(path => apiFetch(`/api/v1/${path}`, { signal })));
      setData({ services, 'units-of-measure': units, 'tax-rates': taxes, groups });
    } catch (err) {
      if (err.name === 'AbortError') return;
      setData(null);
      setError(err.status === 403 ? 'Chỉ Quản trị hệ thống được quản lý danh mục.'
        : err.status === 401 ? 'Hãy đăng nhập hoặc chọn người dùng để quản lý danh mục.' : err.message);
    } finally { if (!signal?.aborted) setLoading(false); }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  function open(row = null) {
    setEditor({ id: row?.id ?? null });
    setErrors({}); setFormError(''); setNotice('');
    setForm(row ? { ...row, rate: tab === 'tax-rates' ? Number((row.rate * 100).toFixed(2)) : undefined } : {
      code: '', name: '', description: '', serviceGroupId: '', unitOfMeasureId: '', taxRateId: '', rate: '', isMandatoryOnPayment: false,
    });
  }
  function close() { if (!busy) { setEditor(null); setAction(null); } }
  const change = (key, value) => setForm(previous => ({ ...previous, [key]: value }));

  async function save(event) {
    event.preventDefault(); setBusy(true); setErrors({}); setFormError('');
    const payload = tab === 'services' ? {
      code: form.code, name: form.name, description: form.description,
      serviceGroupId: form.serviceGroupId, unitOfMeasureId: form.unitOfMeasureId, taxRateId: form.taxRateId,
      isMandatoryOnPayment: form.isMandatoryOnPayment,
    } : { name: form.name, description: form.description, ...(tab === 'tax-rates' ? { rate: Number((Number(form.rate) / 100).toFixed(4)) } : {}) };
    try {
      await apiFetch(`/api/v1/${tab}${editor.id ? `/${editor.id}` : ''}`, { method: editor.id ? 'PUT' : 'POST', body: JSON.stringify(payload) });
      setEditor(null); setNotice('Đã lưu danh mục thành công.'); await load();
    } catch (err) { setFormError(err.message); setErrors(err.errors ?? {}); }
    finally { setBusy(false); }
  }
  async function executeAction() {
    setBusy(true); setFormError('');
    try {
      await apiFetch(`/api/v1/services/${action.row.id}${action.type === 'deactivate' ? '/deactivate' : ''}`, { method: action.type === 'deactivate' ? 'POST' : 'DELETE' });
      setNotice(action.type === 'deactivate' ? 'Đã ngừng sử dụng dịch vụ.' : 'Đã xóa dịch vụ.'); setAction(null); await load();
    } catch (err) { setFormError(err.message); }
    finally { setBusy(false); }
  }
  const field = (key, label, options = {}) => <label className="block text-sm font-medium text-[#475569]" key={key}>
    {label}{options.required && ' *'}
    <input className={inputClass} value={form[key] ?? ''} onChange={e => change(key, e.target.value)} aria-invalid={!!errors[key]} {...options} />
    {errors[key] && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors[key]}</span>}
  </label>;
  const select = (key, label, rows, disabled = false) => <label className="block text-sm font-medium text-[#475569]">
    {label} *
    <select aria-label={label} className={inputClass} required value={form[key] ?? ''} onChange={e => change(key, e.target.value)} disabled={disabled} aria-invalid={!!errors[key]}>
      <option value="">Chọn {label.toLocaleLowerCase('vi-VN')}</option>
      {rows.map(row => <option key={row.id} value={row.id}>{row.name}{key === 'taxRateId' ? ` (${percent(row.rate)}%)` : ''}</option>)}
    </select>
    {errors[key] && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors[key]}</span>}
  </label>;
  const rows = (data?.[tab] ?? []).filter(row => row.name.toLocaleLowerCase('vi-VN').includes(q.trim().toLocaleLowerCase('vi-VN'))
    || row.code?.toLowerCase().includes(q.trim().toLowerCase())).filter(row => tab !== 'services' || ((!group || row.serviceGroupId === group) && (!status || row.status === status)));
  const title = tabs.find(([key]) => key === tab)[1];

  return <div className="space-y-6 text-[#0F172A]">
    <div className="flex flex-wrap items-center justify-between gap-4">
      <div><h1 className="text-2xl font-heading font-bold">Danh mục dịch vụ</h1><p className="mt-1 text-sm text-[#475569]">Quản lý dịch vụ, đơn vị tính và thuế suất dùng chung.</p></div>
      <div className="flex gap-3"><Button variant="secondary" icon={RefreshCw} disabled={loading || busy} onClick={() => load()}>Làm mới</Button>{canManageCatalog && <Button icon={Plus} disabled={!data || loading || busy} onClick={() => open()}>Thêm {title.toLocaleLowerCase('vi-VN')}</Button>}</div>
    </div>
    <div className="flex gap-2 border-b border-[#E2E8F0]" role="tablist" aria-label="Danh mục">
      {tabs.map(([key, label]) => <button key={key} role="tab" aria-selected={tab === key} className={`px-4 py-3 text-sm font-semibold border-b-2 ${tab === key ? 'border-[#0F766E] text-[#0F766E]' : 'border-transparent text-[#475569]'}`} onClick={() => { setTab(key); setQ(''); setNotice(''); }}>{label}</button>)}
    </div>
    {error && <AlertBanner type="error" title="Không tải được danh mục" message={error} />}
    {notice && <p role="status" className="text-sm text-[#15803D]">{notice}</p>}
    <div className="bg-white border border-[#E2E8F0] rounded-lg p-4 flex flex-wrap gap-4">
      <label className="text-sm text-[#475569] flex-1 min-w-48">Tìm kiếm<input className={inputClass} placeholder="Nhập mã hoặc tên" value={q} onChange={e => setQ(e.target.value)} /></label>
      {tab === 'services' && <><label className="text-sm text-[#475569]">Nhóm dịch vụ<select aria-label="Nhóm dịch vụ" className={inputClass} value={group} onChange={e => setGroup(e.target.value)}><option value="">Tất cả nhóm</option>{data?.groups.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></label>
        <label className="text-sm text-[#475569]">Trạng thái<select aria-label="Trạng thái" className={inputClass} value={status} onChange={e => setStatus(e.target.value)}><option value="">Tất cả trạng thái</option><option value="Active">Đang sử dụng</option><option value="Inactive">Ngừng sử dụng</option></select></label></>}
    </div>
    <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-x-auto"><table className="w-full text-sm text-left">
      <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]"><tr>{[...(tab === 'services' ? ['Mã / Tên dịch vụ', 'Nhóm', 'Đơn vị tính', 'Thuế suất', 'Bắt buộc thanh toán', 'Trạng thái'] : tab === 'tax-rates' ? ['Tên thuế suất', 'Tỷ lệ', 'Mô tả'] : ['Tên đơn vị tính', 'Mô tả']), ...(canManageCatalog ? ['Thao tác'] : [])].map(label => <th className="px-4 py-3 whitespace-nowrap" key={label}>{label}</th>)}</tr></thead>
      <tbody className="divide-y divide-[#E2E8F0]">
        {(loading || rows.length === 0) && <tr><td colSpan={canManageCatalog ? 7 : 6} className="p-8 text-center text-[#475569]">{loading ? 'Đang tải danh mục…' : error ? 'Chưa tải được dữ liệu.' : 'Không có dữ liệu phù hợp.'}</td></tr>}
        {!loading && rows.map(row => <tr key={row.id} className="hover:bg-[#F8FAFC]">
          <td className="px-4 py-3"><p className="font-semibold">{row.code ?? row.name}</p>{row.code && <p className="mt-1 text-[#475569]">{row.name}</p>}</td>
          {tab === 'services' ? <><td className="px-4 py-3">{row.groupName}</td><td className="px-4 py-3">{row.unit}</td><td className="px-4 py-3 tabular-nums">{percent(row.defaultTaxRate)}%</td><td className="px-4 py-3">{row.isMandatoryOnPayment ? 'Có' : 'Không'}</td><td className="px-4 py-3 whitespace-nowrap">{row.status === 'Active' ? 'Đang sử dụng' : 'Ngừng sử dụng'}</td></> : <>{tab === 'tax-rates' && <td className="px-4 py-3 tabular-nums">{percent(row.rate)}%</td>}<td className="px-4 py-3">{row.description || '—'}</td></>}
          {canManageCatalog && <td className="px-4 py-3"><div className="flex justify-end gap-2 whitespace-nowrap"><Button size="sm" variant="secondary" onClick={() => open(row)} aria-label={`Sửa ${row.name}`}>Sửa</Button>
            {tab === 'services' && <>{row.status === 'Active' && <Button size="sm" variant="secondary" onClick={() => { setAction({ type: 'deactivate', row }); setFormError(''); }}>Ngừng sử dụng</Button>}
              <Button size="sm" variant="secondary" disabled={row.isInUse} title={row.isInUse ? 'Dịch vụ đã dùng chỉ được ngừng sử dụng.' : 'Xóa dịch vụ chưa dùng'} onClick={() => { setAction({ type: 'delete', row }); setFormError(''); }}>Xóa</Button></>}
          </div></td>}
        </tr>)}
      </tbody>
    </table></div>
    <Modal isOpen={!!editor} onClose={close} title={`${editor?.id ? 'Sửa' : 'Thêm'} ${title.toLocaleLowerCase('vi-VN')}`} footer={<><Button variant="secondary" onClick={close} disabled={busy}>Hủy</Button><Button type="submit" form="catalog-form" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu'}</Button></>}>
      <form id="catalog-form" onSubmit={save} className="space-y-4">
        {formError && <p role="alert" className="text-sm text-[#BE123C]">{formError}</p>}
        {tab === 'services' && field('code', 'Mã dịch vụ', { required: true, maxLength: 30, disabled: form.isIdentityLocked })}
        {field('name', tab === 'services' ? 'Tên dịch vụ' : tab === 'tax-rates' ? 'Tên thuế suất' : 'Tên đơn vị tính', { required: true, maxLength: tab === 'units-of-measure' ? 30 : 150, disabled: tab === 'units-of-measure' && form.isNameLocked })}
        {tab === 'services' && <>{select('serviceGroupId', 'Nhóm dịch vụ', data?.groups ?? [])}{select('unitOfMeasureId', 'Đơn vị tính', data?.['units-of-measure'] ?? [], form.isIdentityLocked)}{select('taxRateId', 'Thuế suất mặc định', data?.['tax-rates'] ?? [])}
          {form.isIdentityLocked && <p className="text-xs text-[#475569]">Dịch vụ đã phát sinh nghiệp vụ: không thể đổi mã và đơn vị tính.</p>}
          <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={!!form.isMandatoryOnPayment} onChange={e => change('isMandatoryOnPayment', e.target.checked)} />Bắt buộc trên bảng thanh toán</label></>}
        {tab === 'tax-rates' && <>{field('rate', 'Tỷ lệ (%)', { required: true, type: 'number', min: 0, max: 100, step: '0.01', disabled: form.hasBeenUsed })}{form.hasBeenUsed && <p className="text-xs text-[#475569]">Thuế suất đã dùng: muốn đổi tỷ lệ hãy tạo mục mới.</p>}</>}
        {tab === 'units-of-measure' && form.isNameLocked && <p className="text-xs text-[#475569]">Đơn vị tính đã phát sinh nghiệp vụ: chỉ được sửa mô tả.</p>}
        <label className="block text-sm font-medium text-[#475569]">Mô tả<textarea className={`${inputClass} h-24 py-2`} maxLength={2000} value={form.description ?? ''} onChange={e => change('description', e.target.value)} /></label>
      </form>
    </Modal>
    <Modal isOpen={!!action} onClose={close} title={action?.type === 'delete' ? 'Xóa dịch vụ' : 'Ngừng sử dụng dịch vụ'} footer={<><Button variant="secondary" disabled={busy} onClick={close}>Hủy</Button><Button disabled={busy} onClick={executeAction}>{busy ? 'Đang xử lý…' : 'Xác nhận'}</Button></>}>
      <p className="text-sm">{action?.type === 'delete' ? 'Xóa vĩnh viễn' : 'Ngừng sử dụng'} dịch vụ <strong>{action?.row.name}</strong>?</p>
      {action?.type === 'deactivate' && <p className="mt-2 text-sm text-[#475569]">Hồ sơ cũ được giữ nguyên. Dịch vụ sẽ không được chọn khi lập hồ sơ mới.</p>}
      {formError && <p role="alert" className="mt-3 text-sm text-[#BE123C]">{formError}</p>}
    </Modal>
  </div>;
}
