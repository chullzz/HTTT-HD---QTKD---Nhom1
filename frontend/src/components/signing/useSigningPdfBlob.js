import { useCallback, useEffect, useRef, useState } from 'react';

export function cloneSigningSession(session) {
  return session
    ? { ...session, signRounds: session.signRounds.map((round) => ({ ...round })) }
    : null;
}

/**
 * Quản lý vòng đời Blob URL PDF, AbortController và bộ đếm xem trước dùng chung cho các trang ký điện tử.
 */
export function useSigningPdfBlob(fetchPdfBlobUrl) {
  const [pdfUrl, setPdfUrl] = useState(null);
  const [pdfLoading, setPdfLoading] = useState(false);
  const [pdfError, setPdfError] = useState(null);

  const blobUrlRef = useRef(null);
  const callbackTimerRef = useRef(null);
  const activeControllerRef = useRef(null);
  const pdfControllerRef = useRef(null);
  const isMountedRef = useRef(true);

  const replacePdfBlobUrl = useCallback((nextUrl) => {
    if (blobUrlRef.current && blobUrlRef.current.startsWith('blob:')) {
      URL.revokeObjectURL(blobUrlRef.current);
    }
    blobUrlRef.current = nextUrl;
    setPdfUrl(nextUrl);
  }, []);

  const clearCallbackTimer = useCallback(() => {
    if (callbackTimerRef.current) {
      clearTimeout(callbackTimerRef.current);
      callbackTimerRef.current = null;
    }
  }, []);

  const abortInFlightRequests = useCallback(() => {
    activeControllerRef.current?.abort();
    activeControllerRef.current = null;
    pdfControllerRef.current?.abort();
    pdfControllerRef.current = null;
  }, []);

  useEffect(() => {
    isMountedRef.current = true;
    return () => {
      isMountedRef.current = false;
      abortInFlightRequests();
      clearCallbackTimer();
      if (blobUrlRef.current && blobUrlRef.current.startsWith('blob:')) {
        URL.revokeObjectURL(blobUrlRef.current);
      }
    };
  }, [abortInFlightRequests, clearCallbackTimer]);

  const loadPdfFromServer = useCallback(
    async (targetSessionId, parentSignal = null) => {
      pdfControllerRef.current?.abort();
      const controller = new AbortController();
      pdfControllerRef.current = controller;

      const onParentAbort = () => controller.abort();
      if (parentSignal) {
        if (parentSignal.aborted) {
          controller.abort();
          return;
        }
        parentSignal.addEventListener('abort', onParentAbort, { once: true });
      }

      setPdfLoading(true);
      setPdfError(null);
      try {
        const nextUrl = await fetchPdfBlobUrl(targetSessionId, { signal: controller.signal });
        if (controller.signal.aborted || !isMountedRef.current) {
          if (nextUrl?.startsWith('blob:')) URL.revokeObjectURL(nextUrl);
          return;
        }
        replacePdfBlobUrl(nextUrl);
      } catch (err) {
        if (controller.signal.aborted || !isMountedRef.current) return;
        setPdfError(err);
      } finally {
        parentSignal?.removeEventListener('abort', onParentAbort);
        if (!controller.signal.aborted && isMountedRef.current) {
          setPdfLoading(false);
        }
      }
    },
    [fetchPdfBlobUrl, replacePdfBlobUrl],
  );

  return {
    pdfUrl,
    pdfLoading,
    pdfError,
    setPdfError,
    replacePdfBlobUrl,
    loadPdfFromServer,
    abortInFlightRequests,
    clearCallbackTimer,
    callbackTimerRef,
    activeControllerRef,
    isMountedRef,
  };
}
