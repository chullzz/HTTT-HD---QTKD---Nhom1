# Từ chối luôn kết thúc; Yêu cầu sửa luôn trả về; gửi lại chạy lại từ bước đầu

Mỗi Bước duyệt có ba hành động: Đồng ý, Yêu cầu sửa, Từ chối. **Từ chối** kết thúc Hồ sơ vĩnh viễn (CTR-04, PB-06). **Yêu cầu sửa** trả Hồ sơ về Người phụ trách. Sau khi sửa, Gửi duyệt lại tạo một **Lượt duyệt mới chạy từ bước đầu**, nên Pháp chế xem lại cả khi người yêu cầu sửa là Ban Giám đốc (khớp UC phụ lục A6).

Ngoại lệ cho Bảng giá (PRC-06): xem [ADR 0009](0009-bang-gia-tu-choi-duoc-sua-va-gui-lai.md).

PB-16 có tiêu chí "chọn được khi bị từ chối thì kết thúc hay trả về sửa": bỏ tiêu chí này, vì nó trùng với hành động Yêu cầu sửa và mâu thuẫn với PB-06.

## Considered Options

- Gửi lại quay thẳng về bước đã yêu cầu sửa: nhanh hơn, nhưng nội dung đã sửa có thể chưa được các bước trước kiểm tra lại.
