import React, { useCallback, useEffect, useState } from 'react';
import { ArrowDown, ArrowUp, CheckCircle2, Plus, RefreshCw } from 'lucide-react';
import Button from '../components/ui/Button';
import Modal from '../components/ui/Modal';
import AlertBanner from '../components/ui/AlertBanner';
import { EmptyState, ErrorState, LoadingState } from '../components/ui/ListState';
import { apiFetch } from '../services/api';
import { confirmDialog, showToast } from '../services/feedback';
import {
  REJECTION_BEHAVIOR_LABELS, approverLabel, moveStepIds, toStepDraft, toStepPayload, validateStepDraft,
} from '../services/workflowStepHelpers';

// UC-13, PB-15 (TASK-54): phiên bản Quy trình phê duyệt theo Loại hồ sơ.
// UC-14, PB-16 (TASK-55): thêm, sửa, xóa, sắp xếp Bước duyệt của bản Nháp. Kích hoạt ở TASK-57.
const url = '/api/v1/workflows';
const inputClass = 'mt-1 w-full h-10 px-3 rounded border border-[#CBD5E1] bg-white text-[#0F172A] focus:outline-[#0284C7]';
const statusLabels = { Draft: 'Nháp', Active: 'Đang kích hoạt', Inactive: 'Ngừng sử dụng' };

export default function WorkflowPage() {
  const [types, setTypes] = useState([]);
  const [documentType, setDocumentType] = useState('');
  const [rows, setRows] = useState([]);
  const [selectedId, setSelectedId] = useState(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [editor, setEditor] = useState(null); // { id?, name, description, sourceWorkflowId, version? }
  const [errors, setErrors] = useState({});
  const [busy, setBusy] = useState(false);
  const [approverOptions, setApproverOptions] = useState(null); // { roles, users }
  const [stepEditor, setStepEditor] = useState(null); // toStepDraft(...)
  const [stepErrors, setStepErrors] = useState({});
  const [activation, setActivation] = useState(null); // { row, loading, preview, error, stepErrors }

  useEffect(() => {
    const controller = new AbortController();
    apiFetch('/api/v1/document-types', { signal: controller.signal })
      .then(data => {
        setTypes(data);
        setDocumentType(previous => previous || data[0]?.code || '');
        if (data.length === 0) setLoading(false);
      })
      .catch(err => {
        if (err.name !== 'AbortError') {
          setError(err.status === 403 ? 'Chỉ Quản trị hệ thống được cấu hình Quy trình phê duyệt.' : err.message);
          setLoading(false);
        }
      });
    return () => controller.abort();
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    apiFetch(`${url}/approver-options`, { signal: controller.signal })
      .then(setApproverOptions)
      .catch(err => { if (err.name !== 'AbortError') setApproverOptions({ roles: [], users: [] }); });
    return () => controller.abort();
  }, []);

  const load = useCallback(async (signal) => {
    if (!documentType) return;
    setLoading(true); setError(null);
    try { const data = await apiFetch(`${url}?documentType=${encodeURIComponent(documentType)}`, { signal }); setRows(data); return data; }
    catch (err) { if (err.name !== 'AbortError') { setRows([]); setError(err.message); } }
    finally { if (!signal?.aborted) setLoading(false); }
  }, [documentType]);

  useEffect(() => {
    const controller = new AbortController();
    load(controller.signal);
    return () => controller.abort();
  }, [load]);

  const selected = rows.find(row => row.id === selectedId) ?? null;
  const active = rows.find(row => row.status === 'Active');
  const selectedType = types.find(type => type.code === documentType);
  // Loại hồ sơ ngừng sử dụng chỉ xem được phiên bản cũ, không tạo phiên bản mới.
  const typeInactive = selectedType?.status === 'Inactive';

  function open(value) { setErrors({}); setEditor(value); }
  function close() { if (!busy) setEditor(null); }
  function closeActivation() { if (!busy) setActivation(null); }

  async function openActivate(row) {
    setActivation({ row, loading: true, preview: null, error: '', stepErrors: [] });
    try {
      const preview = await apiFetch(`${url}/${row.id}/activation-preview`);
      setActivation({ row, loading: false, preview, error: '', stepErrors: [] });
    } catch (err) {
      setActivation({
        row,
        loading: false,
        preview: null,
        error: err.message || 'Không kiểm tra được điều kiện kích hoạt.',
        stepErrors: err.payload?.stepErrors ?? [],
      });
    }
  }

  async function confirmActivate() {
    if (!activation?.preview || busy) return;
    setBusy(true);
    setActivation(prev => prev ? { ...prev, error: '', stepErrors: [] } : null);
    try {
      const target = activation.preview.targetWorkflow;
      const result = await apiFetch(`${url}/${target.id}/activate`, {
        method: 'POST',
        body: JSON.stringify({ version: target.version }),
      });
      setActivation(null);
      setSelectedId(result.activatedWorkflow.id);
      showToast({
        title: result.previousActiveVersionNumber
          ? `Đã kích hoạt phiên bản v${result.activatedWorkflow.versionNumber} (thay cho v${result.previousActiveVersionNumber}).`
          : `Đã kích hoạt phiên bản v${result.activatedWorkflow.versionNumber}.`,
      });
      await load();
    } catch (err) {
      setActivation(prev => prev ? {
        ...prev,
        error: err.message || 'Không thể kích hoạt phiên bản quy trình.',
        stepErrors: err.payload?.stepErrors ?? [],
      } : null);
      if (err.status === 409 || err.status === 404) await load();
    } finally {
      setBusy(false);
    }
  }

  async function save(event) {
    event.preventDefault(); setBusy(true); setErrors({});
    try {
      const saved = await apiFetch(editor.id ? `${url}/${editor.id}` : url, {
        method: editor.id ? 'PUT' : 'POST',
        body: JSON.stringify({ documentType, name: editor.name, description: editor.description, sourceWorkflowId: editor.sourceWorkflowId || null, version: editor.version ?? null }),
      });
      setEditor(null); setSelectedId(saved.id);
      showToast({ title: editor.id ? 'Đã lưu phiên bản Nháp.' : `Đã tạo phiên bản Nháp v${saved.versionNumber}.` });
      await load();
    } catch (err) {
      let message = err.message;
      setErrors(err.errors ?? {});
      if (err.status === 409 || (err.status === 404 && editor.id)) {
        const data = await load();
        if (editor.id && data) {
          const fresh = data.find(row => row.id === editor.id);
          if (fresh?.status === 'Draft') {
            setEditor({ id: fresh.id, name: fresh.name, description: fresh.description ?? '', version: fresh.version });
          } else {
            setEditor(null);
            if (!fresh) setSelectedId(null);
            if (err.status === 404) message = 'Phiên bản Nháp này không còn tồn tại (có thể vừa bị xóa).';
          }
        }
      }
      showToast({ type: 'error', title: 'Chưa thể lưu phiên bản quy trình', message });
    } finally { setBusy(false); }
  }

  function openStep(step) { setStepErrors({}); setStepEditor(toStepDraft(step)); }
  function closeStep() { if (!busy) setStepEditor(null); }

  // Mỗi thao tác trên bước trả về phiên bản mới; 409 (bản không còn Nháp hoặc vừa bị sửa) và 404 thì tải lại.
  async function changeSteps(request, successMessage) {
    setBusy(true);
    try {
      const saved = await apiFetch(request.path, { method: request.method, body: request.body && JSON.stringify(request.body) });
      setRows(previous => previous.map(row => (row.id === saved.id ? saved : row)));
      showToast({ title: successMessage });
      return true;
    } catch (err) {
      if (err.status === 409 || err.status === 404) { await load(); showToast({ type: 'error', title: 'Chưa thể thay đổi Bước duyệt', message: err.message }); return true; }
      throw err;
    } finally { setBusy(false); }
  }

  async function saveStep(event) {
    event.preventDefault();
    const clientErrors = validateStepDraft(stepEditor);
    setStepErrors(clientErrors);
    if (Object.keys(clientErrors).length > 0) return;
    const path = stepEditor.id ? `${url}/${selected.id}/steps/${stepEditor.id}` : `${url}/${selected.id}/steps`;
    try {
      const done = await changeSteps(
        { path, method: stepEditor.id ? 'PUT' : 'POST', body: toStepPayload(stepEditor, selected.version) },
        stepEditor.id ? 'Đã lưu Bước duyệt.' : 'Đã thêm Bước duyệt.');
      if (done) setStepEditor(null);
    } catch (err) {
      showToast({ type: 'error', title: 'Chưa thể lưu Bước duyệt', message: err.message });
      setStepErrors(Object.fromEntries(Object.entries(err.errors ?? {}).map(([key, value]) => [key, [].concat(value).join(' ')])));
    }
  }

  async function removeStep(step) {
    const confirmed = await confirmDialog({
      title: 'Xóa Bước duyệt?', message: `Xóa Bước ${step.orderNo} "${step.name}" khỏi phiên bản Nháp này.`, confirmLabel: 'Xóa', destructive: true,
    });
    if (!confirmed) return;
    try { await changeSteps({ path: `${url}/${selected.id}/steps/${step.id}?version=${selected.version}`, method: 'DELETE' }, 'Đã xóa Bước duyệt.'); }
    catch (err) { showToast({ type: 'error', title: 'Chưa thể xóa Bước duyệt', message: err.message }); }
  }

  async function moveStep(index, delta) {
    const stepIds = moveStepIds(selected.steps.map(step => step.id), index, delta);
    if (!stepIds) return;
    try { await changeSteps({ path: `${url}/${selected.id}/steps/order`, method: 'PUT', body: { stepIds, version: selected.version } }, 'Đã đổi thứ tự Bước duyệt.'); }
    catch (err) { showToast({ type: 'error', title: 'Chưa thể đổi thứ tự Bước duyệt', message: err.message }); }
  }

  async function remove(row) {
    const confirmed = await confirmDialog({
      title: 'Xóa phiên bản Nháp?', message: `Xóa phiên bản Nháp v${row.versionNumber} "${row.name}". Không khôi phục được.`, confirmLabel: 'Xóa', destructive: true,
    });
    if (!confirmed) return;
    setBusy(true);
    try { await apiFetch(`${url}/${row.id}`, { method: 'DELETE' }); setSelectedId(null); showToast({ title: 'Đã xóa phiên bản Nháp.' }); }
    catch (err) { showToast({ type: 'error', title: 'Chưa thể xóa phiên bản Nháp', message: err.message }); }
    finally {
      await load();
      setBusy(false);
    }
  }

  return <div className="space-y-6 text-[#0F172A]">
    <div className="flex flex-wrap items-end justify-between gap-4">
      <div><h1 className="text-2xl font-heading font-bold">Quy trình phê duyệt</h1><p className="mt-1 text-sm text-[#475569]">Mỗi lần thay đổi quy trình là một phiên bản mới; Hồ sơ đang duyệt vẫn chạy theo phiên bản đã gửi.</p></div>
      <div className="flex flex-wrap items-end gap-3">
        <label className="text-sm font-medium text-[#475569]">Loại hồ sơ
          <select className={inputClass} value={documentType} onChange={e => { setDocumentType(e.target.value); setSelectedId(null); }}>
            {types.map(type => <option key={type.id} value={type.code}>{type.name} ({type.code}){type.status === 'Active' ? '' : ' · Ngừng sử dụng'}</option>)}
          </select>
        </label>
        <Button variant="secondary" icon={RefreshCw} disabled={loading || busy || !documentType} onClick={() => load()}>Làm mới</Button>
        <Button icon={Plus} disabled={loading || busy || !selectedType || typeInactive} title={typeInactive ? 'Loại hồ sơ đã ngừng sử dụng' : undefined} onClick={() => open({ name: '', description: '', sourceWorkflowId: active?.id ?? '' })}>Tạo phiên bản mới</Button>
      </div>
    </div>
    <div className="bg-white border border-[#E2E8F0] rounded-lg overflow-x-auto"><table className="w-full text-sm text-left">
      <thead className="bg-[#F8FAFC] border-b-2 border-[#CBD5E1] text-[#475569]"><tr>{['Phiên bản', 'Tên quy trình', 'Trạng thái', 'Số bước'].map(label => <th className="px-4 py-3 whitespace-nowrap" key={label}>{label}</th>)}</tr></thead>
      <tbody className="divide-y divide-[#E2E8F0]">
        {loading ? <LoadingState colSpan={4} />
          : error ? <ErrorState colSpan={4} title="Không tải được Quy trình phê duyệt" message={error} onRetry={documentType ? () => load() : undefined} />
            : rows.length === 0 && <EmptyState colSpan={4} title="Loại hồ sơ này chưa có Quy trình phê duyệt." />}
        {!loading && !error && rows.map(row => <tr key={row.id} onClick={() => setSelectedId(row.id)} aria-selected={row.id === selectedId} className={`cursor-pointer ${row.id === selectedId ? 'bg-[#E0F2FE]' : 'hover:bg-[#F8FAFC]'}`}>
          <td className="px-4 py-3"><button type="button" className="font-semibold underline-offset-2 hover:underline" onClick={() => setSelectedId(row.id)}>v{row.versionNumber}</button></td>
          <td className="px-4 py-3">{row.name}</td>
          <td className="px-4 py-3 whitespace-nowrap">{statusLabels[row.status]}</td>
          <td className="px-4 py-3">{row.steps.length}</td>
        </tr>)}
      </tbody>
    </table></div>
    {selected && <section className="bg-white border border-[#E2E8F0] rounded-lg p-4 space-y-4" aria-label="Chi tiết phiên bản">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-lg font-semibold">v{selected.versionNumber} · {selected.name} · {statusLabels[selected.status]}</h2>
        {selected.status === 'Draft'
          ? <div className="flex flex-wrap gap-2"><Button size="sm" icon={CheckCircle2} disabled={busy} onClick={() => openActivate(selected)}>Kích hoạt</Button><Button size="sm" variant="secondary" disabled={busy} onClick={() => open({ id: selected.id, name: selected.name, description: selected.description ?? '', version: selected.version })}>Sửa</Button><Button size="sm" variant="destructive" disabled={busy} onClick={() => remove(selected)}>Xóa</Button></div>
          : <p className="text-sm text-[#475569]">Phiên bản đã dùng không sửa được. Muốn thay đổi, hãy tạo phiên bản mới sao chép từ phiên bản này.</p>}
      </div>
      {selected.description && <p className="text-sm text-[#475569]">{selected.description}</p>}
      {selectedType && <p className="text-sm text-[#475569]">
        Khi bị Từ chối: <span className="font-semibold text-[#0F172A]">{REJECTION_BEHAVIOR_LABELS[selectedType.rejectionBehavior] ?? selectedType.rejectionBehavior}</span>, áp dụng cho mọi bước; đổi ở màn hình Loại hồ sơ.
      </p>}
      <div className="flex items-center justify-between gap-3">
        <h3 className="font-semibold">Bước duyệt</h3>
        {selected.status === 'Draft' && <Button size="sm" icon={Plus} disabled={busy || !approverOptions} onClick={() => openStep(null)}>Thêm bước</Button>}
      </div>
      {selected.steps.length === 0
        ? <p className="text-sm text-[#475569]">Chưa có Bước duyệt.{selected.status === 'Draft' ? ' Phiên bản cần ít nhất một bước để kích hoạt.' : ''}</p>
        : <ol className="divide-y divide-[#E2E8F0] text-sm">{selected.steps.map((step, index) => <li key={step.id} className="flex flex-wrap items-center gap-3 py-2">
          <span className="font-semibold">Bước {step.orderNo}.</span><span>{step.name}</span>
          <span className="text-[#475569]">{approverLabel(step, approverOptions)}</span>
          {selected.status === 'Draft' && <span className="ml-auto flex gap-2">
            <Button size="sm" variant="ghost" icon={ArrowUp} aria-label={`Đưa bước ${step.orderNo} lên`} disabled={busy || index === 0} onClick={() => moveStep(index, -1)}>Lên</Button>
            <Button size="sm" variant="ghost" icon={ArrowDown} aria-label={`Đưa bước ${step.orderNo} xuống`} disabled={busy || index === selected.steps.length - 1} onClick={() => moveStep(index, 1)}>Xuống</Button>
            <Button size="sm" variant="secondary" disabled={busy || !approverOptions} onClick={() => openStep(step)}>Sửa</Button>
            <Button size="sm" variant="destructive" disabled={busy} onClick={() => removeStep(step)}>Xóa</Button>
          </span>}
        </li>)}</ol>}
    </section>}
    <Modal isOpen={!!stepEditor} onClose={closeStep} title={stepEditor?.id ? 'Sửa Bước duyệt' : 'Thêm Bước duyệt'} footer={<><Button variant="secondary" onClick={closeStep} disabled={busy}>Hủy</Button><Button type="submit" form="workflow-step-form" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu bước'}</Button></>}>
      <form id="workflow-step-form" onSubmit={saveStep} className="space-y-4">
        <label className="block text-sm font-medium text-[#475569]">Tên bước *
          <input className={inputClass} maxLength={200} value={stepEditor?.name ?? ''} onChange={e => setStepEditor(previous => ({ ...previous, name: e.target.value }))} aria-invalid={!!stepErrors.name} />
          {stepErrors.name && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{stepErrors.name}</span>}
        </label>
        <fieldset className="text-sm text-[#475569]">
          <legend className="font-medium">Người xử lý *</legend>
          <div className="mt-1 flex gap-6">
            {[['role', 'Theo Vai trò'], ['user', 'Người dùng cụ thể']].map(([kind, label]) => <label key={kind} className="flex items-center gap-2">
              <input type="radio" name="approver-kind" value={kind} checked={stepEditor?.kind === kind} onChange={() => { setStepEditor(previous => ({ ...previous, kind })); setStepErrors(previous => ({ ...previous, approver: undefined })); }} />{label}
            </label>)}
          </div>
        </fieldset>
        {stepEditor?.kind === 'role'
          ? <label className="block text-sm font-medium text-[#475569]">Vai trò
            <select className={inputClass} value={stepEditor.roleCode} onChange={e => setStepEditor(previous => ({ ...previous, roleCode: e.target.value }))} aria-invalid={!!stepErrors.approver}>
              <option value="">Chọn Vai trò</option>
              {(approverOptions?.roles ?? []).map(role => <option key={role.code} value={role.code}>{role.name} ({role.approverCount} người duyệt được)</option>)}
            </select>
          </label>
          : <label className="block text-sm font-medium text-[#475569]">Người dùng
            <select className={inputClass} value={stepEditor?.userId ?? ''} onChange={e => setStepEditor(previous => ({ ...previous, userId: e.target.value }))} aria-invalid={!!stepErrors.approver}>
              <option value="">Chọn Người dùng</option>
              {(approverOptions?.users ?? []).filter(user => user.canApprove || user.id === stepEditor?.userId).map(user => <option key={user.id} value={user.id}>{user.fullName} · {user.roleName}{user.canApprove ? '' : ' (không còn duyệt được)'}</option>)}
            </select>
          </label>}
        {stepErrors.approver && <p role="alert" className="text-xs text-[#BE123C]">{stepErrors.approver}</p>}
        <p className="text-xs text-[#475569]">Mọi người giữ Vai trò đều thấy Hồ sơ ở bước này, ai xử lý trước thì bước hoàn thành; người Gửi duyệt không tự duyệt Hồ sơ của mình.</p>
      </form>
    </Modal>
    <Modal isOpen={!!editor} onClose={close} title={editor?.id ? 'Sửa phiên bản Nháp' : 'Tạo phiên bản mới'} footer={<><Button variant="secondary" onClick={close} disabled={busy}>Hủy</Button><Button type="submit" form="workflow-form" disabled={busy}>{busy ? 'Đang lưu…' : 'Lưu'}</Button></>}>
      <form id="workflow-form" onSubmit={save} className="space-y-4">
        <label className="block text-sm font-medium text-[#475569]">Tên quy trình *
          <input className={inputClass} required maxLength={200} value={editor?.name ?? ''} onChange={e => setEditor(previous => ({ ...previous, name: e.target.value }))} aria-invalid={!!errors.name} />
          {errors.name && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors.name}</span>}
        </label>
        <label className="block text-sm font-medium text-[#475569]">Mô tả
          <textarea className={`${inputClass} h-20 py-2`} maxLength={1000} value={editor?.description ?? ''} onChange={e => setEditor(previous => ({ ...previous, description: e.target.value }))} placeholder={editor?.id ? '' : 'Để trống thì lấy mô tả của phiên bản sao chép'} />
          {errors.description && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors.description}</span>}
        </label>
        {!editor?.id && <label className="block text-sm font-medium text-[#475569]">Bước duyệt ban đầu
          <select className={inputClass} value={editor?.sourceWorkflowId ?? ''} onChange={e => setEditor(previous => ({ ...previous, sourceWorkflowId: e.target.value }))}>
            <option value="">Tạo trống</option>
            {rows.map(row => <option key={row.id} value={row.id}>Sao chép từ v{row.versionNumber} · {row.name} ({statusLabels[row.status]})</option>)}
          </select>
          {errors.sourceWorkflowId && <span role="alert" className="block mt-1 text-xs text-[#BE123C]">{errors.sourceWorkflowId}</span>}
        </label>}
      </form>
    </Modal>
    <Modal
      isOpen={!!activation}
      onClose={closeActivation}
      title={activation ? `Kích hoạt quy trình v${activation.row.versionNumber}` : 'Kích hoạt quy trình'}
      footer={
        <>
          <Button variant="secondary" onClick={closeActivation} disabled={busy}>Đóng</Button>
          {activation?.preview && (
            <Button icon={CheckCircle2} onClick={confirmActivate} disabled={busy || activation.loading}>
              {busy ? 'Đang kích hoạt…' : 'Xác nhận kích hoạt'}
            </Button>
          )}
        </>
      }
    >
      {activation?.loading && <p className="text-sm text-[#475569]">Đang kiểm tra điều kiện kích hoạt…</p>}
      {activation?.error && (
        <div className="space-y-2">
          <AlertBanner type="error" title="Không thể kích hoạt phiên bản" message={activation.error} />
          {activation.stepErrors?.length > 0 && (
            <ul className="list-disc pl-5 text-xs text-[#BE123C] space-y-1">
              {activation.stepErrors.map((se, index) => (
                <li key={`${se.orderNo}-${index}`}>
                  Bước {se.orderNo} ({se.stepName}): {se.message}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
      {activation?.preview && (
        <div className="space-y-4 text-sm">
          <AlertBanner
            type={activation.preview.runningInstanceCount > 0 ? 'warning' : 'info'}
            title={`Có ${activation.preview.runningInstanceCount} hồ sơ đang chờ duyệt`}
            message="Hồ sơ đang duyệt sẽ tiếp tục chạy theo phiên bản cũ đến khi hoàn tất; hồ sơ gửi duyệt mới sau khi kích hoạt sẽ áp dụng phiên bản mới."
          />
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="rounded border border-[#E2E8F0] bg-[#F8FAFC] p-3 space-y-2">
              <p className="text-xs font-semibold text-[#64748B] uppercase">Phiên bản đang áp dụng</p>
              {activation.preview.currentActiveWorkflow ? (
                <>
                  <p className="font-semibold">
                    v{activation.preview.currentActiveWorkflow.versionNumber} · {activation.preview.currentActiveWorkflow.name}
                  </p>
                  <ol className="space-y-1 text-xs text-[#475569]">
                    {activation.preview.currentActiveWorkflow.steps.map(step => (
                      <li key={step.id}>
                        Bước {step.orderNo}: {step.name} ({step.approverRoleCode || step.approverUserId})
                      </li>
                    ))}
                  </ol>
                </>
              ) : (
                <p className="text-xs text-[#64748B]">Chưa có phiên bản nào đang kích hoạt.</p>
              )}
            </div>
            <div className="rounded border border-[#BAE6FD] bg-[#F0F9FF] p-3 space-y-2">
              <p className="text-xs font-semibold text-[#0369A1] uppercase">Phiên bản sẽ kích hoạt</p>
              <p className="font-semibold">
                v{activation.preview.targetWorkflow.versionNumber} · {activation.preview.targetWorkflow.name}
              </p>
              <ol className="space-y-1 text-xs text-[#0F172A]">
                {activation.preview.targetWorkflow.steps.map(step => (
                  <li key={step.id}>
                    Bước {step.orderNo}: {step.name} ({step.approverRoleCode || step.approverUserId})
                  </li>
                ))}
              </ol>
            </div>
          </div>
        </div>
      )}
    </Modal>
  </div>;
}
