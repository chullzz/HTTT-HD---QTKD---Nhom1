// Nhãn dùng chung cho màn hình Quản lý người dùng (UC-08, PB-08).
// Trạng thái lấy từ cột users.status: Active là "Đang hoạt động"; Locked / Suspended do UC-22 (Khóa tài khoản) đặt.

export const STATUS_LABELS = {
  Active: 'Đang hoạt động',
  Locked: 'Đã khóa',
  Suspended: 'Tạm ngưng'
};

export const STATUS_BADGES = {
  Active: 'active',
  Locked: 'error',
  Suspended: 'warning'
};

// Chức danh theo UC-08 bước 4.
export const JOB_TITLES = ['Nhân viên', 'Trưởng phòng', 'Giám đốc'];

export const ORGANIZATION_LABELS =
  'Mỗi người dùng thuộc đúng một Phòng ban (Kinh doanh, Khai thác, Kế toán, Pháp chế, Ban Giám đốc, Quản trị hệ thống) và có đúng một Vai trò.';
