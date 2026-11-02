const API_BASE_URL = import.meta.env.VITE_API_URL || '';

export async function submitContractForApproval(contract, note = '', submitter) {
  const idempotencyKey = `submit-${contract.id}`;
  const response = await fetch(`${API_BASE_URL}/api/contracts/${encodeURIComponent(contract.id)}/submit`, {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      'Idempotency-Key': idempotencyKey
    },
    body: JSON.stringify({ contract, note, submitter })
  });

  let payload = {};
  try {
    payload = await response.json();
  } catch {
    throw new Error('Phản hồi từ máy chủ không hợp lệ.');
  }

  if (!response.ok) {
    throw new Error(payload.message || 'Không thể gửi hồ sơ trình duyệt.');
  }

  return payload;
}
