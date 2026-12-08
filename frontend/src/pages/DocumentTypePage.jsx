import React, { useCallback, useEffect, useState } from 'react';
import { Plus, RefreshCw } from 'lucide-react';
import Button from '../components/ui/Button';
import Modal from '../components/ui/Modal';
import AlertBanner from '../components/ui/AlertBanner';
import { apiFetch } from '../services/api';

// UC-12, PB-14 (TASK-53): khai báo Loại hồ sơ và hành vi khi bị Từ chối (ADR 0016).
const url = '/api/v1/document-types';
const inputClass = 'mt-1 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-[#0F172A] disabled:bg-[#F1F5F9] disabled:text-[#475569] focus:outline-[#0284C7]';
const rejectionLabels = { Terminate: 'Kết thúc', AllowResubmit: 'Cho sửa và gửi lại' };
const lines = text => text.split('\n').map(line => line.trim()).filter(Boolean);

export default function DocumentTypePage() {
  const [rows, setRows] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [notice, setNotice] = useState('');
  const [warning, setWarning] = useState('');
  const [editor, setEditor] = useState(null);
  const [form, setForm] = useState({});
  const [errors, setErrors] = useState({});
  const [formError, setFormError] = useState('');
  const [busy, setBusy] = useState(false);

  const load = useCallback(async (signal) => {
    setLoading(true); setError(null);
    try { const data = await apiFetch(url, { signal }); setRows(data); return data; }
    catch (err) {
      if (err.name === 'AbortError') return;
      setRows([]);
      setError(err.status === 403 ? 'Chỉ Quản trị hệ thống được khai báo Loại hồ sơ.' : err.message);
    } finally { if (!signal?.aborted) setLoading(false); }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  function open(row = null) {
    setErrors({}); setFormError(''); setNotice(''); setWarning('');
    setEditor(row ?? {});
    setForm(row
      ? { ...row, requiredFields: row.requiredFields.join('\n'), requiredAttachments: row.requiredAttachments.join('\n') }
      : { code: '', name: '', numberPrefix: '', requiredFields: '', requiredAttachments: '', rejectionBehavior: 'Terminate', status: 'Active' });
  }
  function close() { if (!busy) setEditor(null); }
  const change = (key, value) => setForm(previous => ({ ...previous, [key]: value }));

  async function save(event) {
    event.preventDefault(); setBusy(true); setErrors({}); setFormError('');
    const payload = {
      code: form.code, name: form.name, numberPrefix: form.numberPrefix,
      requiredFields: lines(form.requiredFields), requiredAttachments: lines(form.requiredAttachments),
      rejectionBehavior: form.rejectionBehavior, status: form.status, version: editor.version ?? null,
    };
    try {
      const saved = await apiFetch(editor.id ? `${url}/${editor.id}` : url, { method: editor.id ? 'PUT' : 'POST', body: JSON.stringify(payload) });
      setEditor(null);
      setNotice('Đã lưu Loại hồ sơ.');
      setWarning(saved && !saved.activeWorkflow
        ? 'Loại hồ sơ chưa có Quy trình phê duyệt đang kích hoạt: chưa Gửi duyệt được Hồ sơ thuộc loại này.'
        : '');
      await load();
    } catch (err) {
      setFormError(err.message); setErrors(err.errors ?? {});
      // Người khác vừa sửa: nạp lại cả editor lẫn form theo dữ liệu mới, tránh lưu đè bằng dữ liệu cũ.
      if (err.payload?.code === 'document_type.stale') {
        const fresh = (await load())?.find(row => row.id === editor.id);
        if (fresh) { open(fresh); setFormError(err.message); }
      }
    } finally { setBusy(false); }
  }

  const field = (key, label, options = {}) => <label className="block text-sm font-medium text-[#475569]">
    {label}{options.required && ' *'}
    <input className={inputClass} value={form[key] ?? ''} onChange={e => change(key, e.target.value)} aria-invalid={!!errors[key]} {...options} />
    {errors[key] && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors[key]}</span>}
  </label>;
  const list = (key, label) => <label className="block text-sm font-medium text-[#475569]">
    {label} <span className="font-normal">(mỗi dòng một mục)</span>
    <textarea className={`${inputClass} h-24 py-2`} value={form[key] ?? ''} onChange={e => change(key, e.target.value)} />
  </label>;

  return <div className="space-y-6 text-[#0F172A]">
    <div className="flex flex-wrap items-center justify-between gap-4">
      <div><h1 className="text-2xl font-heading font-bold">Loại hồ sơ</h1><p className="mt-1 text-sm text-[#475569]">Khai báo thông tin, tệp bắt buộc và hành vi khi Hồ sơ bị Từ chối.</p></div>
      <div className="flex gap-3"><Button variant="secondary" icon={RefreshCw} disabled={loading || busy} onClick={() => load()}>Làm mới</Button><Button icon={Plus} disabled={loading || busy || !!error} onClick={() => open()}>Thêm Loại hồ sơ</Button></div>
    </div>
    {error && <AlertBanner type="error" title="Không tải được Loại hồ sơ" message={error} />}
    {notice && <p role="status" className="text-sm text-[#15803D]">{notice}</p>}
    {warning && <AlertBanner type="warning" message={warning} />}
    <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-x-auto"><table className="w-full text-sm text-left">
      <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]"><tr>{['Mã / Tên', 'Tiền tố', 'Khi bị Từ chối', 'Quy trình đang áp dụng', 'Trạng thái', 'Thao tác'].map(label => <th className="px-4 py-3 whitespace-nowrap" key={label}>{label}</th>)}</tr></thead>
      <tbody className="divide-y divide-[#E2E8F0]">
        {(loading || rows.length === 0) && <tr><td colSpan={6} className="p-8 text-center text-[#475569]">{loading ? 'Đang tải…' : 'Chưa có Loại hồ sơ.'}</td></tr>}
        {!loading && rows.map(row => <tr key={row.id} className="hover:bg-[#F8FAFC]">
          <td className="px-4 py-3"><p className="font-semibold">{row.code}</p><p className="mt-1 text-[#475569]">{row.name}</p></td>
          <td className="px-4 py-3">{row.numberPrefix}</td>
          <td className="px-4 py-3">{rejectionLabels[row.rejectionBehavior]}</td>
          <td className="px-4 py-3">{row.activeWorkflow ? `${row.activeWorkflow.name} (v${row.activeWorkflow.versionNumber})` : <span className="text-[#B45309]">Chưa có quy trình kích hoạt</span>}</td>
          <td className="px-4 py-3 whitespace-nowrap">{row.status === 'Active' ? 'Đang sử dụng' : 'Ngừng sử dụng'}</td>
          <td className="px-4 py-3"><Button size="sm" variant="secondary" onClick={() => open(row)} aria-label={`Sửa ${row.name}`}>Sửa</Button></td>
        </tr>)}
      </tbody>
    </table></div>
    <Modal isOpen={!!editor} onClose={close} title={editor?.id ? 'Sửa Loại hồ sơ' : 'Thêm Loại hồ sơ'} footer={<><Button variant="secondary" onClick={close} disabled={busy}>Hủy</Button><Button type="submit" form="document-type-form" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu'}</Button></>}>
      <form id="document-type-form" onSubmit={save} className="space-y-4">
        {formError && <p role="alert" className="text-sm text-[#BE123C]">{formError}</p>}
        {editor?.id && !editor.activeWorkflow && <AlertBanner type="warning" message="Loại hồ sơ chưa có Quy trình phê duyệt đang kích hoạt: chưa Gửi duyệt được Hồ sơ thuộc loại này." />}
        {field('code', 'Mã loại', { required: true, maxLength: 30, disabled: editor?.isCodeLocked })}
        {editor?.isCodeLocked && <p className="text-xs text-[#475569]">Loại hồ sơ đã được sử dụng: không thể đổi mã.</p>}
        {field('name', 'Tên loại', { required: true, maxLength: 150 })}
        {field('numberPrefix', 'Tiền tố đánh số', { required: true, maxLength: 10 })}
        {list('requiredFields', 'Thông tin bắt buộc')}
        {list('requiredAttachments', 'Tệp bắt buộc')}
        <fieldset className="text-sm"><legend className="font-medium text-[#475569]">Khi bị Từ chối *</legend>
          {Object.entries(rejectionLabels).map(([value, label]) => <label key={value} className="mt-2 flex items-center gap-2"><input type="radio" name="rejectionBehavior" value={value} checked={form.rejectionBehavior === value} onChange={() => change('rejectionBehavior', value)} />{label}</label>)}
        </fieldset>
        <label className="block text-sm font-medium text-[#475569]">Trạng thái *
          <select className={inputClass} value={form.status ?? 'Active'} onChange={e => change('status', e.target.value)}><option value="Active">Đang sử dụng</option><option value="Inactive">Ngừng sử dụng</option></select>
          {errors.status && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors.status}</span>}
        </label>
      </form>
    </Modal>
  </div>;
}
