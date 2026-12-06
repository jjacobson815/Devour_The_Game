export type AssetMode = 'single' | 'sprite_4x2' | 'evolution_3stage';
export type CameraAngle = 'top_down_90' | 'iso_25d_60';
export type AnimationAction = 'idle_pulse' | 'swim_wiggle' | 'attack_lunge' | 'split_death';
export type BackgroundStyle = 'chromakey_magenta' | 'dark_void';
export type StylePreset = 'razor_inked' | 'painterly_bioluminescent' | 'hyper_stylized';
export interface GeneratedAsset {
  id: string;
  url: string;
  base64: string;
  mimeType: string;
  mediaId: string;
  prompt: string;
  mode: AssetMode;
  camera: CameraAngle;
  action: AnimationAction;
  background: BackgroundStyle;
  stylePreset: StylePreset;
  subject: string;
  createdAt: number;
}