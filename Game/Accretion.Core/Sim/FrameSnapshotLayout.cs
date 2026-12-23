namespace Accretion.Core.Sim;

/// <summary>
/// Shared binary word-offset and stride layout for the zero-allocation flat typed-array
/// browser-wasm frame snapshot ABI. Every word is 4 bytes and readable from JS via
/// Int32Array (i32) and Float32Array (f32) views over the exact same linear-memory slice.
/// Keep in sync with Game/Accretion.WebWasm/contract.json.
/// </summary>
public static class FrameSnapshotLayout
{
    public const int AbiVersion = 1;

    // Header (40 words: indices 0..39)
    public const int HeaderOffset = 0;
    public const int HeaderWords = 40;

    public const int H_Tick = 0;                 // i32 (uint)
    public const int H_TierIndex = 1;            // i32 (1..5)
    public const int H_Ruleset = 2;              // i32 (0=ClassicArena, 1=CampaignStadium)
    public const int H_Outcome = 3;              // i32 (MatchOutcome)
    public const int H_Stage = 4;                // i32 (Area1Stage)
    public const int H_BioAnchorsRemaining = 5;  // i32
    public const int H_WorldExtentX = 6;         // f32
    public const int H_WorldExtentY = 7;         // f32
    public const int H_PlayerAlive = 8;          // i32 (0/1)
    public const int H_PlayerLevel = 9;          // i32
    public const int H_PlayerDraftOpen = 10;     // i32 (0/1)
    public const int H_DraftChoice0 = 11;        // i32 (-1 if closed)
    public const int H_DraftChoice1 = 12;        // i32 (-1 if closed)
    public const int H_DraftChoice2 = 13;        // i32 (-1 if closed)
    public const int H_PlayerPendingDrafts = 14; // i32
    public const int H_PlayerMassLog10 = 15;     // f32
    public const int H_PlayerProgress = 16;      // f32
    public const int H_PlayerRespawnsLeft = 17;  // i32
    public const int H_PlayerConsumedCount = 18; // i32
    public const int H_PlayerKills = 19;         // i32
    public const int H_PlayerCooldown0 = 20;     // i32
    public const int H_PlayerCooldown1 = 21;     // i32
    public const int H_PlayerCooldown2 = 22;     // i32
    public const int H_PlayerCooldown3 = 23;     // i32
    public const int H_PlayerMaxCooldown0 = 24;  // i32
    public const int H_PlayerMaxCooldown1 = 25;  // i32
    public const int H_PlayerMaxCooldown2 = 26;  // i32
    public const int H_PlayerMaxCooldown3 = 27;  // i32
    public const int H_PlayerActiveFlags = 28;   // i32 bitmask (ActiveFlag*)
    public const int H_PlayerSynergyFlags = 29;  // i32 bitmask (1 << MutationTag)
    public const int H_PlayerMutationMask = 30;  // i32 (u32 bitmask)
    public const int H_AutopilotActive = 31;     // i32 (0/1)
    public const int H_AttractorCount = 32;      // i32 (0..MaxAttractors)
    public const int H_BodyCount = 33;           // i32 (0..MaxBodies)
    public const int H_WallCount = 34;           // i32 (0..MaxWalls)
    public const int H_ZoneCount = 35;           // i32 (0..MaxZones)
    public const int H_EventCount = 36;          // i32 (0..MaxEvents)
    public const int H_PlayerLanceDirX = 37;     // f32
    public const int H_PlayerLanceDirY = 38;     // f32
    public const int H_SovereignIntegrity = 39;  // f32 (0..1)

    // Active status flag bits (playerActiveFlags and attractor.activeFlags)
    public const int ActiveFlagSurge = 1 << 0;
    public const int ActiveFlagJet = 1 << 1;
    public const int ActiveFlagDash = 1 << 2;
    public const int ActiveFlagPhaseParry = 1 << 3;
    public const int ActiveFlagDestabilized = 1 << 4;
    public const int ActiveFlagAtpSurge = 1 << 5;
    public const int ActiveFlagParalysis = 1 << 6;
    public const int ActiveFlagIsolation = 1 << 7;
    public const int ActiveFlagInvuln = 1 << 8;
    public const int ActiveFlagLashCooldown = 1 << 9;

    // Attractors section (8 * 14 = 112 words)
    public const int MaxAttractors = 8;
    public const int AttractorStride = 14;
    public const int AttractorsOffset = HeaderOffset + HeaderWords; // 40
    public const int A_Id = 0;               // i32
    public const int A_IsRival = 1;          // i32 (0/1)
    public const int A_Alive = 2;            // i32 (0/1)
    public const int A_Archetype = 3;        // i32 (0..2)
    public const int A_PosX = 4;             // f32
    public const int A_PosY = 5;             // f32
    public const int A_VelX = 6;             // f32
    public const int A_VelY = 7;             // f32
    public const int A_HorizonRadius = 8;    // f32
    public const int A_InfluenceRadius = 9;  // f32
    public const int A_Progress = 10;        // f32
    public const int A_Spin = 11;            // f32
    public const int A_ActiveFlags = 12;     // i32
    public const int A_OrbitCount = 13;      // i32

    // Live Bodies section (4096 * 12 = 49,152 words)
    public const int MaxBodies = 4096;
    public const int BodyStride = 12;
    public const int BodiesOffset = AttractorsOffset + MaxAttractors * AttractorStride; // 152
    public const int B_PosX = 0;             // f32
    public const int B_PosY = 1;             // f32
    public const int B_VelX = 2;             // f32
    public const int B_VelY = 3;             // f32
    public const int B_Mass = 4;             // f32
    public const int B_MassResistance = 5;   // f32
    public const int B_Strain = 6;           // f32
    public const int B_EntityId = 7;         // i32 (u32)
    public const int B_VisualType = 8;       // i32
    public const int B_BodyClass = 9;        // i32 (BodyClass)
    public const int B_OrbitState = 10;      // i32 (0=Free, 1=Orbiting, 2=Ballistic)
    public const int B_ArmorPlates = 11;     // i32

    // Walls section (64 * 8 = 512 words)
    public const int MaxWalls = 64;
    public const int WallStride = 8;
    public const int WallsOffset = BodiesOffset + MaxBodies * BodyStride; // 49,304
    public const int W_StartX = 0;           // f32
    public const int W_StartY = 1;           // f32
    public const int W_EndX = 2;             // f32
    public const int W_EndY = 3;             // f32
    public const int W_Thickness = 4;        // f32
    public const int W_Kind = 5;             // i32 (WallKind)
    public const int W_Broken = 6;           // i32 (0/1)
    public const int W_StrainRatio = 7;      // f32 (0..1)

    // Zones section (32 * 7 = 224 words)
    public const int MaxZones = 32;
    public const int ZoneStride = 7;
    public const int ZonesOffset = WallsOffset + MaxWalls * WallStride; // 49,816
    public const int Z_CenterX = 0;          // f32
    public const int Z_CenterY = 1;          // f32
    public const int Z_DirX = 2;             // f32
    public const int Z_DirY = 3;             // f32
    public const int Z_Radius = 4;           // f32
    public const int Z_Kind = 5;             // i32 (HazardZoneKind)
    public const int Z_Active = 6;           // i32 (0/1)

    // Recent frame PhysEvents section (64 * 5 = 320 words)
    public const int MaxEvents = 64;
    public const int EventStride = 5;
    public const int EventsOffset = ZonesOffset + MaxZones * ZoneStride; // 50,040
    public const int E_Kind = 0;             // i32 (PhysEventKind)
    public const int E_PosX = 1;             // f32
    public const int E_PosY = 2;             // f32
    public const int E_Value = 3;            // f32
    public const int E_BodyClass = 4;        // i32 (BodyClass)

    // Total 32-bit word capacity (50,360 words = 201,440 bytes)
    public const int TotalWords = EventsOffset + MaxEvents * EventStride;
    public const int TotalBytes = TotalWords * sizeof(int);
}
