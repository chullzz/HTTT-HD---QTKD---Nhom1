// Lấy tệp vừa chọn từ <input type="file">, rồi xóa giá trị input để chọn lại được cùng một tệp sau khi đã gỡ.
// Phải chép ra mảng TRƯỚC khi reset: input.files là FileList "sống", đặt value = '' làm danh sách rỗng ngay,
// nên đọc nó trong hàm cập nhật state của React (chạy sau) sẽ không còn tệp nào.
export function takePickedFiles(input) {
  const picked = Array.from(input?.files ?? []);
  if (input) input.value = '';
  return picked;
}
