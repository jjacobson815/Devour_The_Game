import React, { useState } from 'react';
import { Flow } from 'flow-sdk';
import {
  Sparkles,
  Layers,
  Download,
  Upload,
  Image as ImageIcon,
  Trash2,
  Wand2,
  Box,
  Eye,
  Grid,
  Palette,
  Camera,
  Flame,
  Check,
  AlertCircle,
  HelpCircle,
  X,
  History,
  Save,
} from 'lucide-react';
import {
  AssetMode,
  CameraAngle,
  AnimationAction,
  BackgroundStyle,
  StylePreset,
  GeneratedAsset,
} from './types';
import { DrawingPad } from './components/DrawingPad';
import { FlipbookPlayer } from './components/FlipbookPlayer';
export function App() {
  // --- Left Sidebar States ---
  const [subject, setSubject] = useState<string>(
    'Cybernetic crystal scarab beetle with glowing arcane runes'
  );
  const [assetMode, setAssetMode] = useState<AssetMode>('sprite_4x2');
  const [cameraAngle, setCameraAngle] = useState<CameraAngle>('iso_25d_60');
  const [animationAction, setAnimationAction] = useState<AnimationAction>('idle_pulse');
  const [bgStyle, setBgStyle] = useState<BackgroundStyle>('chromakey_magenta');
  const [stylePreset, setStylePreset] = useState<StylePreset>('painterly_bioluminescent');
  // Master Style Bible
  const [styleBibleImage, setStyleBibleImage] = useState<string | null>(null);
  const [styleBibleMediaId, setStyleBibleMediaId] = useState<string | null>(null);
  // Silhouette Sketch
  const [sketchImage, setSketchImage] = useState<string | null>(null);
  const [sketchMediaId, setSketchMediaId] = useState<string | null>(null);
  // Generation & Display States
  const [isGenerating, setIsGenerating] = useState<boolean>(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [currentAsset, setCurrentAsset] = useState<GeneratedAsset | null>(null);
  const [assetHistory, setAssetHistory] = useState<GeneratedAsset[]>([]);
  // Main Canvas Settings
  const [showGridOverlay, setShowGridOverlay] = useState<boolean>(true);
  const [showInfoModal, setShowInfoModal] = useState<boolean>(false);
  const [isSavingToGallery, setIsSavingToGallery] = useState<boolean>(false);
  const [savedFeedback, setSavedFeedback] = useState<boolean>(false);
  // --- Style Bible Handlers ---
  const handleStyleBibleFileUpload = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = async () => {
      const dataUrl = reader.result as string;
      const base64 = dataUrl.split(',')[1];
      try {
        const uploaded = await Flow.upload({
          base64,
          mimeType: (file.type as 'image/png' | 'image/jpeg') || 'image/png',
          name: 'master_style_bible.png',
        });
        setStyleBibleImage(dataUrl);
        setStyleBibleMediaId(uploaded.mediaId);
      } catch (err) {
        console.error('Failed uploading style bible:', err);
        setStyleBibleImage(dataUrl);
        setStyleBibleMediaId(null);
      }
    };
    reader.readAsDataURL(file);
  };
  const handleSelectStyleBibleFromGallery = async () => {
    try {
      const item = await Flow.media.select({ filter: 'image' });
      if (item) {
        const dataUrl = `data:${item.mimeType};base64,${item.base64}`;
        setStyleBibleImage(dataUrl);
        setStyleBibleMediaId(item.mediaId);
      }
    } catch (err) {
      console.error('Failed selecting style bible from gallery:', err);
    }
  };
  // --- Asset Generation Logic ---
  const handleGenerate = async () => {
    if (!subject.trim()) return;
    setIsGenerating(true);
    setErrorMessage(null);
    try {
      // Build detailed generation prompt
      const modePromptMap: Record<AssetMode, string> = {
        single:
          'A single standalone game asset prop/entity, centered in frame, high detail game item.',
        sprite_4x2:
          'A clean 4x2 grid sprite sheet layout containing exactly 8 evenly-spaced animation frames, ordered left-to-right top-to-bottom for continuous game animation loop.',
        evolution_3stage:
          'A 3-stage evolution strip arranged horizontally left-to-right showing Stage 1 (Basic/Baby), Stage 2 (Evolved/Intermediate), and Stage 3 (Ultimate/Max Power).',
      };
      const cameraPromptMap: Record<CameraAngle, string> = {
        top_down_90: 'Strict 90-degree orthographic top-down camera view perspective from directly overhead.',
        iso_25d_60: '2.5D tilted isometric 60-degree angled camera view with distinct depth and dimensionality.',
      };
      const actionPromptMap: Record<AnimationAction, string> = {
        idle_pulse: 'in a rhythmic breathing idle pulse pose animation cycle.',
        swim_wiggle: 'in a fluid undulating swimming/wiggling motion wave sequence.',
        attack_lunge: 'in a dynamic lunging attack strike weapon action sequence.',
        split_death: 'in a dramatic shattering split death disintegration frame sequence.',
      };
      const presetPromptMap: Record<StylePreset, string> = {
        razor_inked: 'Art Style: Razor-sharp inked line art with bold black contours, high-contrast cel shading, clean graphic vector aesthetic.',
        painterly_bioluminescent: 'Art Style: Painterly bioluminescent glow with rich atmospheric lighting, dark shadows, vibrant neon highlights.',
        hyper_stylized: 'Art Style: Hyper-detailed stylized 3D rendered game visual, ambient occlusion, crisp textures, AAA indie game production art.',
      };
      const bgPromptMap: Record<BackgroundStyle, string> = {
        chromakey_magenta: 'Background: Pure solid uniform #FF00FF bright magenta chromakey green-screen style solid backdrop with sharp zero-bleed edge cutouts.',
        dark_void: 'Background: Pure solid uniform deep pitch black void backdrop, isolated asset.',
      };
      let finalPrompt = `Subject: ${subject.trim()}. ${modePromptMap[assetMode]} ${cameraPromptMap[cameraAngle]} ${actionPromptMap[animationAction]} ${presetPromptMap[stylePreset]} ${bgPromptMap[bgStyle]}`;
      if (styleBibleMediaId) {
        finalPrompt += ' Strictly follow the visual aesthetic, color palette, line weight, and lighting style of the provided style bible image.';
      }
      if (sketchMediaId) {
        finalPrompt += ' Match the outline shape, composition, and silhouette of the provided sketch reference.';
      }
      // Collect reference IDs
      const referenceImageMediaIds: string[] = [];
      if (styleBibleMediaId) referenceImageMediaIds.push(styleBibleMediaId);
      if (sketchMediaId) referenceImageMediaIds.push(sketchMediaId);
      const chosenAspectRatio = assetMode === 'single' ? '1:1' : '16:9';
      const result = await Flow.generate.image({
        prompt: finalPrompt,
        modelDisplayName: '🍌 Nano Banana 2.1',
        aspectRatio: chosenAspectRatio,
        ...(referenceImageMediaIds.length > 0 ? { referenceImageMediaIds } : {}),
      });
      const newAsset: GeneratedAsset = {
        id: Date.now().toString(),
        url: `data:${result.mimeType};base64,${result.base64}`,
        base64: result.base64,
        mimeType: result.mimeType,
        mediaId: result.mediaId,
        prompt: finalPrompt,
        mode: assetMode,
        camera: cameraAngle,
        action: animationAction,
        background: bgStyle,
        stylePreset: stylePreset,
        subject: subject.trim(),
        createdAt: Date.now(),
      };
      setCurrentAsset(newAsset);
      setAssetHistory((prev) => [newAsset, ...prev]);
    } catch (err: any) {
      console.error('Generation error:', err);
      setErrorMessage(err?.message || 'Failed to generate asset. Please try again.');
    } finally {
      setIsGenerating(false);
    }
  };
  // --- Export Handlers ---
  const handleDownloadPNG = async () => {
    if (!currentAsset) return;
    try {
      await Flow.download({
        base64: currentAsset.base64,
        mimeType: currentAsset.mimeType as any,
        filename: `${currentAsset.subject.toLowerCase().replace(/[^a-z0-9]/g, '_')}_${currentAsset.mode}.png`,
      });
    } catch (err) {
      console.error('Download error:', err);
    }
  };
  const handleSaveToGallery = async () => {
    if (!currentAsset) return;
    try {
      setIsSavingToGallery(true);
      await Flow.save({
        base64: currentAsset.base64,
        mimeType: 'image/png',
        name: `${currentAsset.subject} (${currentAsset.mode})`,
      });
      setSavedFeedback(true);
      setTimeout(() => setSavedFeedback(false), 2500);
    } catch (err) {
      console.error('Save to gallery error:', err);
    } finally {
      setIsSavingToGallery(false);
    }
  };
  return (
    <div className="flex flex-col h-full w-full bg-slate-950 text-slate-100 font-sans antialiased overflow-hidden select-none">
      {/* Top Header Bar */}
      <header className="flex items-center justify-between px-4 py-2.5 bg-slate-900/90 border-b border-slate-800 shrink-0 z-20">
        <div className="flex items-center gap-2.5">
          <div className="p-1.5 bg-gradient-to-tr from-cyan-500 to-blue-600 rounded-lg shadow-md shadow-cyan-500/20">
            <Wand2 className="w-4 h-4 text-white" />
          </div>
          <div>
            <div className="flex items-center gap-2">
              <span className="text-sm font-bold tracking-tight text-white">2.5D Sprite Studio</span>
              <span className="text-[10px] font-mono font-semibold bg-cyan-500/10 text-cyan-400 px-2 py-0.5 rounded-full border border-cyan-500/20">
                🍌 Nano Banana 2.1
              </span>
            </div>
            <p className="text-[11px] text-slate-400 hidden sm:block">
              2.5D game assets, 4x2 sprite sheets & evolution strips with live flipbook preview
            </p>
          </div>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={() => setShowInfoModal(true)}
            className="flex items-center gap-1.5 text-xs text-slate-400 hover:text-slate-200 bg-slate-800 hover:bg-slate-700 px-3 py-1.5 rounded-lg border border-slate-700 transition"
          >
            <HelpCircle className="w-3.5 h-3.5" />
            <span>Guide</span>
          </button>
        </div>
      </header>
      {/* Main Container: Mobile Stack, Desktop Split Pane */}
      <div className="flex-1 flex flex-col md:flex-row h-full min-h-0 overflow-hidden">
        {/* Left Sidebar Controls Pane: Scrollable on mobile, fixed width on md+ */}
        <aside className="order-2 md:order-1 flex-1 min-h-0 overflow-y-auto w-full md:w-80 lg:w-96 md:flex-none md:shrink-0 md:h-full bg-slate-900/80 border-t md:border-t-0 md:border-r border-slate-800 p-4 flex flex-col gap-5">
          {/* Master Style Bible Drop Zone */}
          <div className="flex flex-col gap-2 bg-slate-950/60 p-3 rounded-xl border border-slate-800">
            <div className="flex items-center justify-between">
              <span className="text-xs font-bold text-slate-200 flex items-center gap-1.5">
                <Palette className="w-3.5 h-3.5 text-cyan-400" /> Master Style Bible
              </span>
              {styleBibleImage && (
                <button
                  type="button"
                  onClick={() => {
                    setStyleBibleImage(null);
                    setStyleBibleMediaId(null);
                  }}
                  className="text-[10px] text-rose-400 hover:text-rose-300 flex items-center gap-0.5"
                >
                  <Trash2 className="w-3 h-3" /> Clear Style
                </button>
              )}
            </div>
            <p className="text-[11px] text-slate-400">
              Locks art style, line weight, palette, and lighting across all generations.
            </p>
            {styleBibleImage ? (
              <div className="relative w-full h-24 bg-slate-900 rounded-lg overflow-hidden border border-cyan-500/30 group">
                <img src={styleBibleImage} alt="Style Bible" className="w-full h-full object-cover" />
                <div className="absolute inset-0 bg-slate-950/60 opacity-0 group-hover:opacity-100 transition flex items-center justify-center">
                  <span className="text-[10px] text-cyan-300 font-mono">Style Reference Locked</span>
                </div>
              </div>
            ) : (
              <div className="flex items-center gap-2">
                <label className="flex-1 flex items-center justify-center gap-1.5 p-2.5 bg-slate-900 hover:bg-slate-800 border border-dashed border-slate-700 rounded-lg text-xs text-slate-300 cursor-pointer transition">
                  <Upload className="w-3.5 h-3.5 text-cyan-400" />
                  <span>Upload Image</span>
                  <input type="file" accept="image/*" onChange={handleStyleBibleFileUpload} className="hidden" />
                </label>
                <button
                  type="button"
                  onClick={handleSelectStyleBibleFromGallery}
                  className="p-2.5 bg-slate-900 hover:bg-slate-800 border border-slate-700 rounded-lg text-xs text-slate-300 flex items-center justify-center gap-1 transition"
                  title="Select from Flow Gallery"
                >
                  <ImageIcon className="w-3.5 h-3.5 text-cyan-400" />
                </button>
              </div>
            )}
          </div>
          {/* Silhouette Sketch / Drawing Pad */}
          <DrawingPad
            sketchImage={sketchImage}
            sketchMediaId={sketchMediaId}
            onSketchChange={(img, mediaId) => {
              setSketchImage(img);
              setSketchMediaId(mediaId);
            }}
          />
          {/* Asset Mode Selector */}
          <div className="flex flex-col gap-2">
            <label className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
              <Box className="w-3.5 h-3.5 text-cyan-400" /> Asset Generation Mode
            </label>
            <div className="grid grid-cols-3 gap-1.5 bg-slate-950 p-1 rounded-xl border border-slate-800 text-xs">
              <button
                type="button"
                onClick={() => setAssetMode('single')}
                className={`py-2 px-1 rounded-lg font-medium transition text-center ${
                  assetMode === 'single'
                    ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/40 shadow-sm'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                Single Prop
              </button>
              <button
                type="button"
                onClick={() => setAssetMode('sprite_4x2')}
                className={`py-2 px-1 rounded-lg font-medium transition text-center ${
                  assetMode === 'sprite_4x2'
                    ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/40 shadow-sm'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                4x2 Sheet
              </button>
              <button
                type="button"
                onClick={() => setAssetMode('evolution_3stage')}
                className={`py-2 px-1 rounded-lg font-medium transition text-center ${
                  assetMode === 'evolution_3stage'
                    ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/40 shadow-sm'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                3-Stage
              </button>
            </div>
          </div>
          {/* Camera Angle */}
          <div className="flex flex-col gap-2">
            <label className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
              <Camera className="w-3.5 h-3.5 text-cyan-400" /> Camera Angle
            </label>
            <div className="grid grid-cols-2 gap-1.5 bg-slate-950 p-1 rounded-xl border border-slate-800 text-xs">
              <button
                type="button"
                onClick={() => setCameraAngle('top_down_90')}
                className={`py-2 px-2 rounded-lg font-medium transition text-center ${
                  cameraAngle === 'top_down_90'
                    ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/40'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                Strict Top-Down 90°
              </button>
              <button
                type="button"
                onClick={() => setCameraAngle('iso_25d_60')}
                className={`py-2 px-2 rounded-lg font-medium transition text-center ${
                  cameraAngle === 'iso_25d_60'
                    ? 'bg-cyan-500/20 text-cyan-300 border border-cyan-500/40'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                2.5D Isometric 60°
              </button>
            </div>
          </div>
          {/* Animation Action */}
          <div className="flex flex-col gap-2">
            <label className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
              <Flame className="w-3.5 h-3.5 text-cyan-400" /> Animation Action Cycle
            </label>
            <select
              value={animationAction}
              onChange={(e) => setAnimationAction(e.target.value as AnimationAction)}
              className="w-full bg-slate-950 border border-slate-800 rounded-xl px-3 py-2 text-xs text-slate-200 focus:outline-none focus:border-cyan-500"
            >
              <option value="idle_pulse">Idle Pulse (Breathing loop)</option>
              <option value="swim_wiggle">Swim / Wiggle (Fluid motion)</option>
              <option value="attack_lunge">Attack / Lunge (Action strike)</option>
              <option value="split_death">Split / Death (Disintegration)</option>
            </select>
          </div>
          {/* Background Style */}
          <div className="flex flex-col gap-2">
            <label className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
              <Layers className="w-3.5 h-3.5 text-cyan-400" /> Background Chromakey
            </label>
            <div className="grid grid-cols-2 gap-1.5 bg-slate-950 p-1 rounded-xl border border-slate-800 text-xs">
              <button
                type="button"
                onClick={() => setBgStyle('chromakey_magenta')}
                className={`py-2 px-2 rounded-lg font-medium transition flex items-center justify-center gap-1.5 ${
                  bgStyle === 'chromakey_magenta'
                    ? 'bg-fuchsia-500/20 text-fuchsia-300 border border-fuchsia-500/40'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                <span className="w-2.5 h-2.5 rounded-full bg-[#FF00FF] shrink-0 border border-white/20" />
                <span>Magenta #FF00FF</span>
              </button>
              <button
                type="button"
                onClick={() => setBgStyle('dark_void')}
                className={`py-2 px-2 rounded-lg font-medium transition flex items-center justify-center gap-1.5 ${
                  bgStyle === 'dark_void'
                    ? 'bg-slate-800 text-slate-200 border border-slate-600'
                    : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                <span className="w-2.5 h-2.5 rounded-full bg-slate-950 shrink-0 border border-slate-700" />
                <span>Dark Void</span>
              </button>
            </div>
          </div>
          {/* Boldness / Contrast Preset */}
          <div className="flex flex-col gap-2">
            <label className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
              <Eye className="w-3.5 h-3.5 text-cyan-400" /> Boldness & Contrast Preset
            </label>
            <select
              value={stylePreset}
              onChange={(e) => setStylePreset(e.target.value as StylePreset)}
              className="w-full bg-slate-950 border border-slate-800 rounded-xl px-3 py-2 text-xs text-slate-200 focus:outline-none focus:border-cyan-500"
            >
              <option value="razor_inked">Razor-Sharp Inked (Cel-shaded contours)</option>
              <option value="painterly_bioluminescent">Painterly Bioluminescent (Glowing atmosphere)</option>
              <option value="hyper_stylized">Hyper-Detailed Stylized (3D game render)</option>
            </select>
          </div>
          {/* Subject Description Box */}
          <div className="flex flex-col gap-2">
            <label className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
              <Sparkles className="w-3.5 h-3.5 text-cyan-400" /> Subject Description
            </label>
            <textarea
              value={subject}
              onChange={(e) => setSubject(e.target.value)}
              rows={3}
              placeholder="e.g., Cybernetic crystal scarab beetle with glowing arcane runes..."
              className="w-full bg-slate-950 border border-slate-800 rounded-xl p-3 text-xs text-slate-100 placeholder-slate-600 focus:outline-none focus:border-cyan-500 resize-none"
            />
          </div>
          {/* Primary Action Button */}
          <button
            type="button"
            onClick={handleGenerate}
            disabled={isGenerating || !subject.trim()}
            className="w-full py-3 px-4 bg-gradient-to-r from-cyan-500 via-blue-600 to-indigo-600 hover:from-cyan-400 hover:to-indigo-500 disabled:opacity-50 text-white font-bold text-xs tracking-wide uppercase rounded-xl shadow-lg shadow-cyan-500/25 flex items-center justify-center gap-2 transition transform active:scale-98 shrink-0 mt-2"
          >
            {isGenerating ? (
              <>
                <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
                <span>Generating 2.5D Asset...</span>
              </>
            ) : (
              <>
                <Wand2 className="w-4 h-4" />
                <span>Generate Asset & Sprite Sheet</span>
              </>
            )}
          </button>
        </aside>
        {/* Right Main Canvas & Preview Pane */}
        <main className="order-1 md:order-2 shrink-0 min-h-[300px] md:min-h-0 md:flex-1 overflow-y-auto p-4 md:p-6 bg-slate-950 flex flex-col gap-6">
          {errorMessage && (
            <div className="p-3 bg-rose-950/80 border border-rose-800/80 rounded-xl text-rose-300 text-xs flex items-center gap-2 shrink-0">
              <AlertCircle className="w-4 h-4 text-rose-400 shrink-0" />
              <span>{errorMessage}</span>
            </div>
          )}
          {/* Active Asset Display Area */}
          <div className="relative w-full bg-slate-900/80 border border-slate-800 rounded-2xl overflow-hidden flex flex-col items-center justify-center min-h-[320px] md:min-h-[420px] shadow-2xl">
            {isGenerating ? (
              <div className="flex flex-col items-center justify-center p-8 gap-3 text-center">
                <div className="relative w-12 h-12">
                  <div className="absolute inset-0 rounded-full border-2 border-cyan-500/20 border-t-cyan-400 animate-spin" />
                  <div className="absolute inset-2 rounded-full border-2 border-blue-500/20 border-b-blue-400 animate-spin" />
                </div>
                <p className="text-sm font-bold text-cyan-300 animate-pulse">
                  Constructing 2.5D Game Asset...
                </p>
                <p className="text-xs text-slate-500 max-w-xs">
                  Applying style bible, angle projection & chromakey backdrop
                </p>
              </div>
            ) : currentAsset ? (
              <div className="relative w-full h-full flex flex-col items-center justify-center p-4">
                {/* Generated Image Container */}
                <div className="relative max-w-full max-h-[460px] overflow-hidden rounded-xl border border-slate-800 group shadow-2xl bg-slate-950">
                  <img
                    src={currentAsset.url}
                    alt={currentAsset.subject}
                    className="w-full h-full object-contain image-rendering-pixelated max-h-[420px]"
                  />
                  {/* Toggleable Grid Overlay */}
                  {showGridOverlay && (
                    <div className="absolute inset-0 pointer-events-none border border-cyan-500/20">
                      {currentAsset.mode === 'sprite_4x2' && (
                        <div className="w-full h-full grid grid-cols-4 grid-rows-2 border border-cyan-400/30">
                          {Array.from({ length: 8 }).map((_, i) => (
                            <div
                              key={i}
                              className="border border-cyan-400/20 flex items-start justify-start p-1"
                            >
                              <span className="text-[9px] font-mono text-cyan-400/70 bg-slate-950/80 px-1 rounded">
                                #{i + 1}
                              </span>
                            </div>
                          ))}
                        </div>
                      )}
                      {currentAsset.mode === 'evolution_3stage' && (
                        <div className="w-full h-full grid grid-cols-3 grid-rows-1 border border-cyan-400/30">
                          {['Stage 1', 'Stage 2', 'Stage 3'].map((stage, i) => (
                            <div
                              key={i}
                              className="border border-cyan-400/20 flex items-start justify-start p-1"
                            >
                              <span className="text-[9px] font-mono text-cyan-400/70 bg-slate-950/80 px-1 rounded">
                                {stage}
                              </span>
                            </div>
                          ))}
                        </div>
                      )}
                      {currentAsset.mode === 'single' && (
                        <div className="w-full h-full border border-cyan-400/30 flex items-center justify-center">
                          <span className="text-[9px] font-mono text-cyan-400/70 bg-slate-950/80 px-1.5 py-0.5 rounded">
                            Single Asset View
                          </span>
                        </div>
                      )}
                    </div>
                  )}
                </div>
                {/* Quick Action Toolbar */}
                <div className="mt-4 flex items-center justify-between gap-3 w-full max-w-xl flex-wrap">
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={() => setShowGridOverlay(!showGridOverlay)}
                      className={`flex items-center gap-1.5 text-xs px-3 py-1.5 rounded-xl border transition ${
                        showGridOverlay
                          ? 'bg-cyan-500/20 text-cyan-300 border-cyan-500/40'
                          : 'bg-slate-900 text-slate-400 border-slate-800 hover:text-slate-200'
                      }`}
                    >
                      <Grid className="w-3.5 h-3.5" />
                      <span>Grid Overlay</span>
                    </button>
                  </div>
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={handleSaveToGallery}
                      disabled={isSavingToGallery}
                      className="flex items-center gap-1.5 text-xs px-3 py-1.5 bg-slate-900 hover:bg-slate-800 text-slate-300 rounded-xl border border-slate-800 transition"
                    >
                      {savedFeedback ? (
                        <>
                          <Check className="w-3.5 h-3.5 text-emerald-400" />
                          <span className="text-emerald-400">Saved!</span>
                        </>
                      ) : (
                        <>
                          <Save className="w-3.5 h-3.5 text-slate-400" />
                          <span>Save to Gallery</span>
                        </>
                      )}
                    </button>
                    <button
                      type="button"
                      onClick={handleDownloadPNG}
                      className="flex items-center gap-1.5 text-xs px-4 py-1.5 bg-gradient-to-r from-cyan-500 to-blue-600 hover:from-cyan-400 hover:to-blue-500 text-white font-bold rounded-xl shadow-md shadow-cyan-500/20 transition transform active:scale-95"
                    >
                      <Download className="w-3.5 h-3.5" />
                      <span>Export PNG</span>
                    </button>
                  </div>
                </div>
              </div>
            ) : (
              <div className="flex flex-col items-center justify-center p-8 gap-3 text-center text-slate-500">
                <Box className="w-12 h-12 text-slate-700" />
                <p className="text-sm font-semibold text-slate-400">No Generated Asset Yet</p>
                <p className="text-xs max-w-xs text-slate-600">
                  Configure your master style bible, angle, action cycle & prompt in the sidebar, then click Generate.
                </p>
              </div>
            )}
          </div>
          {/* Live Flipbook Animation Player */}
          {currentAsset && (
            <FlipbookPlayer
              imageSrc={currentAsset.url}
              mode={currentAsset.mode}
              showGridOverlay={showGridOverlay}
              onToggleGridOverlay={() => setShowGridOverlay(!showGridOverlay)}
            />
          )}
          {/* Recent Generation History Strip */}
          {assetHistory.length > 0 && (
            <div className="flex flex-col gap-2.5 bg-slate-900/60 p-4 rounded-2xl border border-slate-800">
              <div className="flex items-center justify-between">
                <span className="text-xs font-bold text-slate-300 flex items-center gap-1.5">
                  <History className="w-3.5 h-3.5 text-cyan-400" /> Session History ({assetHistory.length})
                </span>
              </div>
              <div className="flex items-center gap-3 overflow-x-auto pb-1">
                {assetHistory.map((asset) => (
                  <button
                    key={asset.id}
                    type="button"
                    onClick={() => setCurrentAsset(asset)}
                    className={`relative shrink-0 w-20 h-20 rounded-xl overflow-hidden border transition ${
                      currentAsset?.id === asset.id
                        ? 'border-cyan-400 ring-2 ring-cyan-500/30 scale-105'
                        : 'border-slate-800 opacity-60 hover:opacity-100 bg-slate-950'
                    }`}
                  >
                    <img src={asset.url} alt={asset.subject} className="w-full h-full object-cover" />
                    <span className="absolute bottom-0 inset-x-0 text-[8px] font-mono bg-slate-950/80 text-cyan-300 px-1 py-0.5 truncate text-center">
                      {asset.mode === 'sprite_4x2' ? '4x2 Sheet' : asset.mode === 'evolution_3stage' ? '3-Stage' : 'Prop'}
                    </span>
                  </button>
                ))}
              </div>
            </div>
          )}
        </main>
      </div>
      {/* Interactive Guide Modal */}
      {showInfoModal && (
        <div className="fixed inset-0 z-50 bg-slate-950/80 backdrop-blur-sm flex items-center justify-center p-4">
          <div className="bg-slate-900 border border-slate-800 rounded-2xl p-6 max-w-md w-full shadow-2xl flex flex-col gap-4 relative animate-in fade-in zoom-in-95">
            <button
              type="button"
              onClick={() => setShowInfoModal(false)}
              className="absolute top-4 right-4 text-slate-400 hover:text-slate-200"
            >
              <X className="w-4 h-4" />
            </button>
            <div className="flex items-center gap-3">
              <div className="p-2 bg-gradient-to-tr from-cyan-500 to-blue-600 rounded-xl text-white">
                <Wand2 className="w-5 h-5" />
              </div>
              <div>
                <h2 className="text-base font-bold text-white">2.5D Sprite Studio</h2>
                <p className="text-xs text-slate-400">Master Guide & Features</p>
              </div>
            </div>
            <ul className="text-xs text-slate-300 flex flex-col gap-2.5 bg-slate-950/60 p-3.5 rounded-xl border border-slate-800/80">
              <li className="flex items-start gap-2">
                <span className="text-cyan-400 font-bold">•</span>
                <span>
                  <strong>Master Style Bible:</strong> Upload or pick an artwork to lock art style, linework, and lighting consistency.
                </span>
              </li>
              <li className="flex items-start gap-2">
                <span className="text-cyan-400 font-bold">•</span>
                <span>
                  <strong>Silhouette Sketch:</strong> Draw directly on the pad or upload a sketch silhouette to shape the generation.
                </span>
              </li>
              <li className="flex items-start gap-2">
                <span className="text-cyan-400 font-bold">•</span>
                <span>
                  <strong>Live Flipbook Player:</strong> Automatically slices 4x2 grids into 8 frames and tests animation loops in real time at adjustable FPS.
                </span>
              </li>
              <li className="flex items-start gap-2">
                <span className="text-cyan-400 font-bold">•</span>
                <span>
                  <strong>Chromakey Background:</strong> Generates assets on pure magenta #FF00FF for easy edge selection and game engine import.
                </span>
              </li>
            </ul>
            <button
              type="button"
              onClick={() => setShowInfoModal(false)}
              className="w-full py-2.5 bg-gradient-to-r from-cyan-500 to-blue-600 hover:from-cyan-400 hover:to-blue-500 text-white font-bold text-xs rounded-xl transition"
            >
              Got It, Let's Build!
            </button>
          </div>
        </div>
      )}
    </div>
  );
}
export default App;