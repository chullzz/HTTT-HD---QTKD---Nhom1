export const PASSWORD_HINT =
  'Từ 8 đến 100 ký tự, gồm chữ hoa, chữ thường, chữ số và ký tự đặc biệt.';

// Khớp với PasswordPolicy.IsValid ở backend: char.IsUpper/IsLower (Lu/Ll),
// char.IsDigit (Nd) và !char.IsLetterOrDigit (không thuộc L hoặc Nd).
export function isStrongPassword(password) {
  return (
    typeof password === 'string' &&
    password.length >= 8 &&
    password.length <= 100 &&
    /\p{Lu}/u.test(password) &&
    /\p{Ll}/u.test(password) &&
    /\p{Nd}/u.test(password) &&
    /[^\p{L}\p{Nd}]/u.test(password)
  );
}
