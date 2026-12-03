import React, { useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import CustomerPortalLayout from '../../components/customer-portal/CustomerPortalLayout';
import Card from '../../components/ui/Card';
import AlertBanner from '../../components/ui/AlertBanner';
import { activateCustomerAccount } from '../../services/customerApi';

// UC-07.1 bước 6: đường dẫn trong email kích hoạt Tài khoản khách hàng.
export default function CustomerActivatePage() {
  const [searchParams] = useSearchParams();
  const token = searchParams.get('token');
  const [state, setState] = useState({ loading: Boolean(token), account: null, error: null });
  const lastToken = useRef(undefined);

  useEffect(() => {
    if (lastToken.current === token) return;
    lastToken.current = token;

    if (!token) {
      setState({ loading: false, account: null, error: 'Đường dẫn kích hoạt thiếu tham số token.' });
      return;
    }

    setState({ loading: true, account: null, error: null });
    activateCustomerAccount(token)
      .then((result) => setState({ loading: false, account: result.account, error: null }))
      .catch((error) => setState({ loading: false, account: null, error: error.message }));
  }, [token]);

  return (
    <CustomerPortalLayout title="Kích hoạt tài khoản">
      <div className="max-w-xl">
        <Card>
          {state.loading && <p className="text-sm text-[#475569]">Đang xác thực đường dẫn kích hoạt...</p>}

          {state.error && (
            <>
              <AlertBanner type="error" title="Không kích hoạt được" message={state.error} />
              <p className="mt-4 text-sm text-[#475569]">
                Quý khách có thể yêu cầu gửi lại email kích hoạt tại{' '}
                <Link to="/cong-khach-hang/dang-nhap" className="font-semibold text-[#0F766E] hover:underline">
                  trang đăng nhập
                </Link>
                .
              </p>
            </>
          )}

          {state.account && (
            <>
              <AlertBanner
                type="success"
                title="Kích hoạt thành công"
                message={`Tài khoản ${state.account.email} đã ở trạng thái Hoạt động.`}
              />
              {state.account.customerId ? (
                <p className="mt-4 text-sm text-[#475569]">
                  Tài khoản đã được liên kết với Khách hàng <strong>{state.account.customerName}</strong>{' '}
                  ({state.account.customerCode}).
                </p>
              ) : (
                <p className="mt-4 text-sm text-[#475569]">
                  Tài khoản chưa liên kết với Hồ sơ Khách hàng nào. Bộ phận Kinh doanh sẽ liên hệ để xác nhận.
                </p>
              )}
              <Link
                to="/cong-khach-hang/dang-nhap"
                className="mt-5 inline-flex h-10 items-center rounded bg-[#0F766E] px-4 text-sm font-semibold text-white hover:bg-[#115E59]"
              >
                Đăng nhập ngay
              </Link>
            </>
          )}
        </Card>
      </div>
    </CustomerPortalLayout>
  );
}
