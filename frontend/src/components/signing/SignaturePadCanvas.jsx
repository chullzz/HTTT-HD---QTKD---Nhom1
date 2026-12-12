import React, { useEffect, useRef, useState } from 'react';
import { Eraser, PenTool } from 'lucide-react';
import Button from '../ui/Button';
import { shouldResetCanvasOnValueChange } from '../../services/signingHelpers';

/**
 * Khung vẽ chữ ký tay gọn nhẹ bằng HTML5 Canvas (hỗ trợ chuột và màn hình cảm ứng).
 */
export default function SignaturePadCanvas({
  value = null,
  onChange,
  disabled = false,
  signerName = '',
}) {
  const canvasRef = useRef(null);
  const drawingRef = useRef(false);
  const hasStrokeRef = useRef(Boolean(value));
  const prevValueRef = useRef(value);
  const [hasStroke, setHasStroke] = useState(Boolean(value));

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const rect = canvas.getBoundingClientRect();
    const width = Math.max(280, Math.floor(rect.width));
    const height = 136;

    canvas.width = width * dpr;
    canvas.height = height * dpr;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    ctx.scale(dpr, dpr);
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    ctx.lineWidth = 2;
    ctx.strokeStyle = '#0F172A';
  }, []);

  // Chỉ xóa canvas khi prop `value` chuyển từ có dữ liệu sang rỗng (không xóa giữa nét vẽ).
  useEffect(() => {
    if (shouldResetCanvasOnValueChange(prevValueRef.current, value)) {
      const canvas = canvasRef.current;
      const ctx = canvas?.getContext('2d');
      if (canvas && ctx) {
        ctx.clearRect(0, 0, canvas.width, canvas.height);
      }
      hasStrokeRef.current = false;
      setHasStroke(false);
    }
    prevValueRef.current = value;
  }, [value]);

  const getPoint = (event) => {
    const canvas = canvasRef.current;
    const rect = canvas.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const logicalWidth = canvas.width / dpr;
    const logicalHeight = canvas.height / dpr;
    return {
      x: ((event.clientX - rect.left) / (rect.width || 1)) * logicalWidth,
      y: ((event.clientY - rect.top) / (rect.height || 1)) * logicalHeight,
    };
  };

  const handlePointerDown = (event) => {
    if (disabled) return;
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext('2d');
    if (!canvas || !ctx) return;

    canvas.setPointerCapture?.(event.pointerId);
    drawingRef.current = true;
    const pt = getPoint(event);
    ctx.beginPath();
    ctx.moveTo(pt.x, pt.y);
    ctx.lineTo(pt.x + 0.01, pt.y + 0.01);
    ctx.stroke();
    hasStrokeRef.current = true;
    setHasStroke(true);
  };

  const handlePointerMove = (event) => {
    if (!drawingRef.current || disabled) return;
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext('2d');
    if (!canvas || !ctx) return;

    const pt = getPoint(event);
    ctx.lineTo(pt.x, pt.y);
    ctx.stroke();
    if (!hasStrokeRef.current) {
      hasStrokeRef.current = true;
      setHasStroke(true);
    }
  };

  const finishStroke = (event) => {
    if (!drawingRef.current) return;
    drawingRef.current = false;
    const canvas = canvasRef.current;
    if (event?.pointerId != null) {
      canvas?.releasePointerCapture?.(event.pointerId);
    }
    if (canvas && hasStrokeRef.current) {
      onChange?.(canvas.toDataURL('image/png'));
    }
  };

  const handleClear = () => {
    const canvas = canvasRef.current;
    const ctx = canvas?.getContext('2d');
    if (canvas && ctx) {
      ctx.clearRect(0, 0, canvas.width, canvas.height);
    }
    hasStrokeRef.current = false;
    setHasStroke(false);
    onChange?.(null);
  };

  return (
    <div className="space-y-2">
      <div className="relative rounded border border-dashed border-[#CBD5E1] bg-white overflow-hidden">
        <canvas
          ref={canvasRef}
          aria-label="Khung vẽ chữ ký tay"
          onPointerDown={handlePointerDown}
          onPointerMove={handlePointerMove}
          onPointerUp={finishStroke}
          onPointerCancel={finishStroke}
          className={`w-full h-[136px] block touch-none ${disabled ? 'opacity-50 cursor-not-allowed' : 'cursor-crosshair'}`}
        />
        {!hasStroke && (
          <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-[#64748B] px-4 text-center">
            <PenTool size={18} className="mb-1 opacity-70" />
            <p className="text-xs font-medium">Ký trực tiếp vào khung này</p>
            {signerName && <p className="text-xs opacity-80 mt-0.5">{signerName}</p>}
          </div>
        )}
      </div>

      <div className="flex items-center justify-between text-xs text-[#475569]">
        <span>Chữ ký tay sẽ hiển thị kèm con dấu điện tử khi xác nhận.</span>
        <Button
          variant="ghost"
          size="sm"
          icon={Eraser}
          onClick={handleClear}
          disabled={disabled || !hasStroke}
        >
          Xóa vẽ lại
        </Button>
      </div>
    </div>
  );
}
