using System.Runtime.CompilerServices;

namespace Accretion.Core.Physics;

/// <summary>
/// Deterministic trigonometric approximations using basic IEEE 754 float arithmetic so
/// cross-architecture hardware transcendental differences (Intel AVX2 vs AMD Zen 2 vs ARM64) cannot drift.
/// </summary>
public static class DetMath
{
    public const float Pi = 3.1415926535897932f;
    public const float HalfPi = 1.5707963267948966f;
    public const float Tau = 6.2831853071795865f;
    private const float InvTau = 1f / Tau;

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float Sin(float x)
    {
        x -= MathF.Round(x * InvTau) * Tau;
        if (x > HalfPi) x = Pi - x;
        else if (x < -HalfPi) x = -Pi - x;
        float x2 = x * x;
        return x * (1.0f + x2 * (-0.16666667f + x2 * (0.0083333310f + x2 * (-0.0001984127f + x2 * 2.7557319e-6f))));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public static float Cos(float x) => Sin(x + HalfPi);
}
