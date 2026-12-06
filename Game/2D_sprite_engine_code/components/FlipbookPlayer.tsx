import React, { useState, useEffect, useRef } from 'react';
import { Play, Pause, SkipBack, SkipForward, Repeat, Layers, Gauge, Maximize2, Sparkles } from 'lucide-react';
import { AssetMode } from '../types';
interface FlipbookPlayerProps {
  imageSrc: string;
  mode: AssetMode;
  showGridOverlay: boolean;
  onToggleGridOverlay: () => void;
}
export const FlipbookPlayer: React.FC<FlipbookPlayerProps> = ({
  imageSrc,
  mode,
  showGridOverlay,
  onToggleGridOverlay,
}) => {
  const [frames, setFrames] = useState<string[]>([]);
  const [currentFrameIndex, setCurrentFrameIndex] = useState(0);
  const [isPlaying, setIsPlaying] = useState(true);
  const [fps, setFps] = useState(mode === 'sprite_4x2' ? 8 : 4);
  const [pingPong, setPingPong] = useState(false);
  const [isForward, setIsForward] = useState(true);
  // Slicing logic
  useEffect(() => {
    if (!imageSrc) return;
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.onload = () => {
      const canvas = document.createElement('canvas');
      const ctx = canvas.getContext('2d');
      if (!ctx) return;
      let cols = 1;
      let rows = 1;
      if (mode === 'sprite_4x2') {
        cols = 4;
        rows = 2;
      } else if (mode === 'evolution_3stage') {
        cols = 3;
        rows = 1;
      }
      const frameWidth = img.width / cols;
      const frameHeight = img.height / rows;
      canvas.width = frameWidth;
      canvas.height = frameHeight;
      const extractedFrames: string[] = [];
      for (let r = 0; r < rows; r++) {
        for (let c = 0; c < cols; c++) {
          ctx.clearRect(0, 0, frameWidth, frameHeight);
          ctx.drawImage(
            img,
            c * frameWidth,
            r * frameHeight,
            frameWidth,
            frameHeight,
            0,
            0,
            frameWidth,
            frameHeight
          );
          extractedFrames.push(canvas.toDataURL('image/png'));
        }
      }
      setFrames(extractedFrames);
      setCurrentFrameIndex(0);
    };
    img.src = imageSrc;
  }, [imageSrc, mode]);
  // Animation Loop Timer
  useEffect(() => {
    if (!isPlaying || frames.length <= 1) return;
    const intervalMs = 1000 / fps;
    const timer = setInterval(() => {
      setCurrentFrameIndex((prevIndex) => {
        if (!pingPong) {
          return (prevIndex + 1) % frames.length;
        } else {
          if (isForward) {
            if (prevIndex >= frames.length - 1) {
              setIsForward(false);
              return Math.max(0, prevIndex - 1);
            }
            return prevIndex + 1;
          } else {
            if (prevIndex <= 0) {
              setIsForward(true);
              return Math.min(frames.length - 1, prevIndex + 1);
            }
            return prevIndex - 1;
          }
        }
      });
    }, intervalMs);
    return () => clearInterval(timer);
  }, [isPlaying, fps, frames.length, pingPong, isForward]);
  return (
    <div className="bg-slate-900/90 border border-slate-800 rounded-2xl p-4 flex flex-col gap-3 shadow-2xl backdrop-blur-md">
      <div className="flex items-center justify-between border-b border-slate-800/80 pb-2.5">
        <div className="flex items-center gap-2">
          <Sparkles className="w-4 h-4 text-cyan-400" />
          <h3 className="text-xs font-bold uppercase tracking-wider text-slate-200">
            Live Flipbook Animation Preview
          </h3>
          <span className="text-[10px] bg-cyan-500/10 text-cyan-400 font-mono px-2 py-0.5 rounded-full border border-cyan-500/20">
            {frames.length} {frames.length === 1 ? 'Frame' : 'Frames'}
          </span>
        </div>
        <button
          type="button"
          onClick={onToggleGridOverlay}
          className={`flex items-center gap-1.5 text-xs px-2.5 py-1 rounded-lg border transition font-medium ${
            showGridOverlay
              ? 'bg-cyan-500/20 text-cyan-300 border-cyan-500/40 shadow-sm shadow-cyan-500/20'
              : 'bg-slate-800 text-slate-400 border-slate-700 hover:text-slate-200'
          }`}
        >
          <Layers className="w-3.5 h-3.5" />
          Grid Lines
        </button>
      </div>
      {/* Main Flipbook Preview Window */}
      <div className="grid grid-cols-1 md:grid-cols-12 gap-4 items-center">
        {/* Animated Frame Display Area */}
        <div className="md:col-span-7 flex flex-col items-center justify-center bg-slate-950/80 border border-slate-800/80 rounded-xl p-4 relative min-h-[220px] group">
          {frames.length > 0 && frames[currentFrameIndex] ? (
            <div className="relative flex items-center justify-center max-w-[200px] max-h-[200px]">
              <img
                src={frames[currentFrameIndex]}
                alt={`Sprite frame ${currentFrameIndex + 1}`}
                className="w-full h-full object-contain image-rendering-pixelated drop-shadow-[0_10px_20px_rgba(0,0,0,0.8)]"
              />
            </div>
          ) : (
            <div className="text-slate-500 text-xs font-mono">No frames loaded</div>
          )}
          {/* Current Frame Overlay Tag */}
          <div className="absolute bottom-2 left-2 bg-slate-900/90 text-[10px] font-mono text-cyan-400 px-2 py-0.5 rounded border border-slate-800">
            Frame {currentFrameIndex + 1} / {frames.length || 1}
          </div>
        </div>
        {/* Playback Controls & Frame Strip */}
        <div className="md:col-span-5 flex flex-col gap-3 justify-center">
          {/* Play/Pause & Steppers */}
          <div className="flex items-center gap-2 justify-center bg-slate-950/60 p-2 rounded-xl border border-slate-800">
            <button
              type="button"
              onClick={() => {
                setIsPlaying(false);
                setCurrentFrameIndex((prev) => (prev - 1 + frames.length) % (frames.length || 1));
              }}
              className="p-2 bg-slate-800 hover:bg-slate-700 text-slate-300 rounded-lg transition"
              title="Previous Frame"
            >
              <SkipBack className="w-4 h-4" />
            </button>
            <button
              type="button"
              onClick={() => setIsPlaying(!isPlaying)}
              className="p-2.5 bg-gradient-to-r from-cyan-500 to-blue-600 hover:from-cyan-400 hover:to-blue-500 text-white font-bold rounded-xl shadow-lg shadow-cyan-500/20 transition transform active:scale-95"
              title={isPlaying ? 'Pause' : 'Play Loop'}
            >
              {isPlaying ? <Pause className="w-5 h-5" /> : <Play className="w-5 h-5 fill-current" />}
            </button>
            <button
              type="button"
              onClick={() => {
                setIsPlaying(false);
                setCurrentFrameIndex((prev) => (prev + 1) % (frames.length || 1));
              }}
              className="p-2 bg-slate-800 hover:bg-slate-700 text-slate-300 rounded-lg transition"
              title="Next Frame"
            >
              <SkipForward className="w-4 h-4" />
            </button>
            <button
              type="button"
              onClick={() => setPingPong(!pingPong)}
              className={`p-2 rounded-lg border transition ${
                pingPong
                  ? 'bg-amber-500/20 text-amber-300 border-amber-500/40'
                  : 'bg-slate-800 text-slate-400 border-slate-700 hover:text-slate-200'
              }`}
              title="Toggle Ping-Pong Loop"
            >
              <Repeat className="w-4 h-4" />
            </button>
          </div>
          {/* FPS Slider */}
          <div className="bg-slate-950/60 p-3 rounded-xl border border-slate-800 flex flex-col gap-1.5">
            <div className="flex items-center justify-between text-xs font-mono">
              <span className="text-slate-400 flex items-center gap-1.5">
                <Gauge className="w-3.5 h-3.5 text-cyan-400" /> Playback Speed
              </span>
              <span className="text-cyan-300 font-bold">{fps} FPS</span>
            </div>
            <input
              type="range"
              min={1}
              max={24}
              value={fps}
              onChange={(e) => setFps(Number(e.target.value))}
              className="w-full h-1.5 bg-slate-800 rounded-lg appearance-none cursor-pointer accent-cyan-400"
            />
          </div>
          {/* Sliced Frame Micro Thumbnails */}
          {frames.length > 1 && (
            <div className="flex items-center gap-1.5 overflow-x-auto pb-1 max-w-full">
              {frames.map((frame, idx) => (
                <button
                  key={idx}
                  type="button"
                  onClick={() => {
                    setIsPlaying(false);
                    setCurrentFrameIndex(idx);
                  }}
                  className={`relative shrink-0 w-10 h-10 rounded-lg overflow-hidden border transition ${
                    idx === currentFrameIndex
                      ? 'border-cyan-400 ring-2 ring-cyan-500/30 scale-105 bg-cyan-950/40'
                      : 'border-slate-800 opacity-60 hover:opacity-100 bg-slate-950'
                  }`}
                >
                  <img src={frame} alt={`Thumb ${idx + 1}`} className="w-full h-full object-contain" />
                  <span className="absolute bottom-0 right-0 text-[8px] font-mono bg-slate-900/90 text-slate-300 px-1 rounded-tl">
                    {idx + 1}
                  </span>
                </button>
              ))}
            </div>
          )}
        </div>
      </div>
    </div>
  );
};