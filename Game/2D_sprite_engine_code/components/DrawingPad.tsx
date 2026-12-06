import React, { useRef, useState, useEffect } from 'react';
import { Flow } from 'flow-sdk';
import { Pencil, Eraser, RotateCcw, Upload, Image as ImageIcon, Trash2 } from 'lucide-react';
interface DrawingPadProps {
  sketchImage: string | null; // data URL or base64
  sketchMediaId: string | null;
  onSketchChange: (base64DataUrl: string | null, mediaId: string | null) => void;
}
export const DrawingPad: React.FC<DrawingPadProps> = ({
  sketchImage,
  sketchMediaId,
  onSketchChange,
}) => {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const [isDrawing, setIsDrawing] = useState(false);
  const [tool, setTool] = useState<'pencil' | 'eraser'>('pencil');
  const [brushSize, setBrushSize] = useState(6);
  const [isUploading, setIsUploading] = useState(false);
  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    if (!sketchImage) {
      ctx.fillStyle = '#0f172a';
      ctx.fillRect(0, 0, canvas.width, canvas.height);
      // Draw grid lines for guide
      ctx.strokeStyle = '#1e293b';
      ctx.lineWidth = 1;
      for (let x = 0; x < canvas.width; x += 20) {
        ctx.beginPath();
        ctx.moveTo(x, 0);
        ctx.lineTo(x, canvas.height);
        ctx.stroke();
      }
      for (let y = 0; y < canvas.height; y += 20) {
        ctx.beginPath();
        ctx.moveTo(0, y);
        ctx.lineTo(canvas.width, y);
        ctx.stroke();
      }
    } else {
      const img = new Image();
      img.onload = () => {
        ctx.clearRect(0, 0, canvas.width, canvas.height);
        ctx.drawImage(img, 0, 0, canvas.width, canvas.height);
      };
      img.src = sketchImage;
    }
  }, [sketchImage]);
  const startDrawing = (e: React.MouseEvent<HTMLCanvasElement> | React.TouchEvent<HTMLCanvasElement>) => {
    setIsDrawing(true);
    draw(e);
  };
  const stopDrawing = async () => {
    if (!isDrawing) return;
    setIsDrawing(false);
    await syncCanvasToState();
  };
  const draw = (e: React.MouseEvent<HTMLCanvasElement> | React.TouchEvent<HTMLCanvasElement>) => {
    if (!isDrawing) return;
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    const rect = canvas.getBoundingClientRect();
    const clientX = 'touches' in e ? e.touches[0].clientX : e.clientX;
    const clientY = 'touches' in e ? e.touches[0].clientY : e.clientY;
    const x = (clientX - rect.left) * (canvas.width / rect.width);
    const y = (clientY - rect.top) * (canvas.height / rect.height);
    ctx.lineWidth = brushSize;
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    if (tool === 'pencil') {
      ctx.strokeStyle = '#38bdf8'; // Electric sky blue stroke for high clarity silhouette
    } else {
      ctx.strokeStyle = '#0f172a'; // Background slate
    }
    ctx.lineTo(x, y);
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(x, y);
  };
  const syncCanvasToState = async () => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const dataUrl = canvas.toDataURL('image/png');
    const base64 = dataUrl.split(',')[1];
    try {
      setIsUploading(true);
      const uploaded = await Flow.upload({
        base64,
        mimeType: 'image/png',
        name: 'silhouette_sketch.png',
      });
      onSketchChange(dataUrl, uploaded.mediaId);
    } catch (err) {
      console.error('Failed to upload sketch:', err);
      onSketchChange(dataUrl, null);
    } finally {
      setIsUploading(false);
    }
  };
  const handleClear = () => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    ctx.fillStyle = '#0f172a';
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    onSketchChange(null, null);
  };
  const handleFileUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = async () => {
      const dataUrl = reader.result as string;
      const base64 = dataUrl.split(',')[1];
      try {
        setIsUploading(true);
        const uploaded = await Flow.upload({
          base64,
          mimeType: (file.type as 'image/png' | 'image/jpeg') || 'image/png',
          name: file.name,
        });
        onSketchChange(dataUrl, uploaded.mediaId);
      } catch (err) {
        console.error('Failed to upload uploaded file:', err);
        onSketchChange(dataUrl, null);
      } finally {
        setIsUploading(false);
      }
    };
    reader.readAsDataURL(file);
  };
  const handleSelectFromGallery = async () => {
    try {
      const item = await Flow.media.select({ filter: 'image' });
      if (item) {
        const dataUrl = `data:${item.mimeType};base64,${item.base64}`;
        onSketchChange(dataUrl, item.mediaId);
      }
    } catch (err) {
      console.error('Failed selecting media:', err);
    }
  };
  return (
    <div className="bg-slate-900/90 border border-slate-800 rounded-xl p-3 flex flex-col gap-2.5">
      <div className="flex items-center justify-between">
        <span className="text-xs font-semibold text-slate-300 flex items-center gap-1.5">
          <Pencil className="w-3.5 h-3.5 text-cyan-400" /> Silhouette Sketch / Pad
        </span>
        {isUploading && <span className="text-[10px] text-cyan-400 animate-pulse">Syncing...</span>}
      </div>
      <div className="relative w-full aspect-[4/3] bg-slate-950 rounded-lg overflow-hidden border border-slate-800 group">
        <canvas
          ref={canvasRef}
          width={320}
          height={240}
          className="w-full h-full cursor-crosshair touch-none"
          onMouseDown={(e) => {
            const ctx = canvasRef.current?.getContext('2d');
            if (ctx) ctx.beginPath();
            startDrawing(e);
          }}
          onMouseUp={stopDrawing}
          onMouseOut={stopDrawing}
          onMouseMove={draw}
          onTouchStart={(e) => {
            const ctx = canvasRef.current?.getContext('2d');
            if (ctx) ctx.beginPath();
            startDrawing(e);
          }}
          onTouchEnd={stopDrawing}
          onTouchMove={draw}
        />
        {!sketchImage && (
          <div className="absolute inset-0 pointer-events-none flex items-center justify-center text-slate-600 text-[11px] font-mono">
            Draw silhouette shape here
          </div>
        )}
      </div>
      {/* Toolbar */}
      <div className="flex items-center justify-between gap-1.5 flex-wrap text-xs">
        <div className="flex items-center gap-1 bg-slate-950 p-1 rounded-md border border-slate-800">
          <button
            type="button"
            onClick={() => setTool('pencil')}
            className={`p-1.5 rounded transition ${
              tool === 'pencil' ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/30' : 'text-slate-400 hover:text-slate-200'
            }`}
            title="Pencil Draw"
          >
            <Pencil className="w-3.5 h-3.5" />
          </button>
          <button
            type="button"
            onClick={() => setTool('eraser')}
            className={`p-1.5 rounded transition ${
              tool === 'eraser' ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/30' : 'text-slate-400 hover:text-slate-200'
            }`}
            title="Eraser"
          >
            <Eraser className="w-3.5 h-3.5" />
          </button>
          <input
            type="range"
            min={2}
            max={18}
            value={brushSize}
            onChange={(e) => setBrushSize(Number(e.target.value))}
            className="w-12 h-1.5 bg-slate-800 rounded-lg appearance-none cursor-pointer accent-cyan-400"
            title="Brush Size"
          />
        </div>
        <div className="flex items-center gap-1">
          <label
            className="p-1.5 bg-slate-950 hover:bg-slate-800 text-slate-300 rounded-md border border-slate-800 cursor-pointer flex items-center gap-1 text-[11px]"
            title="Upload Sketch File"
          >
            <Upload className="w-3.5 h-3.5 text-slate-400" />
            <input type="file" accept="image/*" onChange={handleFileUpload} className="hidden" />
          </label>
          <button
            type="button"
            onClick={handleSelectFromGallery}
            className="p-1.5 bg-slate-950 hover:bg-slate-800 text-slate-300 rounded-md border border-slate-800 flex items-center gap-1 text-[11px]"
            title="Pick from Flow Gallery"
          >
            <ImageIcon className="w-3.5 h-3.5 text-slate-400" />
          </button>
          <button
            type="button"
            onClick={handleClear}
            className="p-1.5 bg-slate-950 hover:bg-rose-950/40 text-slate-400 hover:text-rose-400 rounded-md border border-slate-800 text-[11px]"
            title="Clear Canvas"
          >
            <Trash2 className="w-3.5 h-3.5" />
          </button>
        </div>
      </div>
    </div>
  );
};