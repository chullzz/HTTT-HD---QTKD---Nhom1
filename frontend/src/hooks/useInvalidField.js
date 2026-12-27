import { useEffect, useRef } from 'react';

// Only move focus after submission. Clearing an error while typing must not steal focus.
export default function useInvalidField(errors, busy) {
  const submitted = useRef(null);
  useEffect(() => {
    if (busy || !submitted.current) return;
    if (Object.keys(errors).length) {
      submitted.current.querySelector('[aria-invalid="true"]:not(:disabled)')?.focus();
    }
    submitted.current = null;
  }, [errors, busy]);
  return event => { submitted.current = event.currentTarget; };
}
