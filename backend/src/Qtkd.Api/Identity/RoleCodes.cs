namespace Qtkd.Api.Identity;

/// <summary>
/// Mã Vai trò (cột <c>roles.code</c>) dùng trong code. Một nguồn duy nhất cho seed (<see cref="IdentitySeed"/>),
/// thuộc tính <c>[Authorize(Roles = ...)]</c> và truy vấn theo vai trò.
/// </summary>
public static class RoleCodes
{
    public const string NhanVienKinhDoanh = "NV_KINH_DOANH";
    public const string TruongPhongKinhDoanh = "TP_KINH_DOANH";
    public const string NhanVienPhapChe = "NV_PHAP_CHE";
    public const string TruongPhongPhapChe = "TP_PHAP_CHE";
    public const string GiamDoc = "GIAM_DOC";
    public const string QuanTri = "QUAN_TRI";
    public const string NhanVienKhaiThac = "NV_KHAI_THAC";
    public const string TruongPhongKhaiThac = "TP_KHAI_THAC";
    public const string NhanVienKeToan = "NV_KE_TOAN";
    public const string TruongPhongKeToan = "TP_KE_TOAN";

    /// <summary>Nhân viên và Trưởng phòng Kinh doanh, dạng dùng cho <c>[Authorize(Roles = ...)]</c> (phân tách bằng dấu phẩy).</summary>
    public const string KinhDoanh = NhanVienKinhDoanh + "," + TruongPhongKinhDoanh;

    /// <summary>Nhân viên và Trưởng phòng Kinh doanh, dạng danh sách dùng trong truy vấn.</summary>
    public static readonly IReadOnlyList<string> KinhDoanhRoles = [NhanVienKinhDoanh, TruongPhongKinhDoanh];

    /// <summary>Nhân viên và Trưởng phòng Khai thác, dạng danh sách dùng trong truy vấn.</summary>
    public static readonly IReadOnlyList<string> KhaiThacRoles = [NhanVienKhaiThac, TruongPhongKhaiThac];

    /// <summary>Nhân viên và Trưởng phòng Kế toán, dạng danh sách dùng trong truy vấn.</summary>
    public static readonly IReadOnlyList<string> KeToanRoles = [NhanVienKeToan, TruongPhongKeToan];
}
