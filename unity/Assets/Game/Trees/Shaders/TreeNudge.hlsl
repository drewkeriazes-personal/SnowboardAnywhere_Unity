// The boughs a rider brushes: pushed out of the way and along as the body goes by, then swinging back behind it and still in
// about a second (GPU Gems 3 ch. 16's interactive bending). Kit/BoughTrail.cs keeps where the body went in that second and
// TreeSnowShed sends it; with no ride the count is 0 and nothing moves.
#ifndef GAME_TREE_NUDGE_INCLUDED
#define GAME_TREE_NUDGE_INCLUDED

#define TREE_NUDGE_MAX 8
// two a point, newest first: the body's middle (Unity) and the point's age (s); the way it went (x, z) and its push, 0..1
float4 _TreeNudge[2 * TREE_NUDGE_MAX];
float _TreeNudgeN;
// how far from the body's middle a bough feels it (m), and the most a bough's tip moves (m)
static const float TREE_NUDGE_REACH = 2.0, TREE_NUDGE_SWING = 0.32;
// the swing back: how fast it dies away (1/s) and turns (rad/s). Under 2% is left after a second
static const float TREE_NUDGE_DIE = 4.0, TREE_NUDGE_TURN = 9.0;

float TreeNudgeSwing(float age) { return exp(-TREE_NUDGE_DIE * age) * cos(TREE_NUDGE_TURN * age); }

// whether any of a crown of radius r (m) round pos can feel the trail: every other tree skips the walk along it
bool TreeNudgeNear(float3 pos, float r)
{
    if (_TreeNudgeN < 0.5) return false;
    float2 a = _TreeNudge[0].xz, b = _TreeNudge[2 * (int)_TreeNudgeN - 2].xz;
    float2 d = pos.xz - 0.5 * (a + b);
    // the trail bends, so it can reach past the middle of its ends by more than half their distance
    float reach = r + TREE_NUDGE_REACH + 0.75 * distance(a, b) + 3.0;
    return dot(d, d) < reach * reach;
}

// how far (m) a bough at p moves, by its lever (0 at the trunk .. 1 at the crown's edge), from the nearest point of the trail
float3 TreeNudge(float3 p, float lever)
{
    float best = TREE_NUDGE_REACH * TREE_NUDGE_REACH, age = 0;
    float3 off = 0, push = 0;
    int n = (int)_TreeNudgeN;
    for (int i = 0; i < n; i++)
    {
        int j = min(i + 1, n - 1);
        float4 a = _TreeNudge[2 * i], b = _TreeNudge[2 * j];
        float3 ab = b.xyz - a.xyz, ap = p - a.xyz;
        float t = saturate(dot(ap, ab) / max(dot(ab, ab), 1e-6));
        float3 o = ap - ab * t;
        float d2 = dot(o, o);
        // where the trail crosses itself the newer pass wins a tie
        if (d2 < best - 1e-4)
        {
            best = d2; off = o; age = lerp(a.w, b.w, t);
            push = lerp(_TreeNudge[2 * i + 1].xyz, _TreeNudge[2 * j + 1].xyz, t);
        }
    }
    float d = sqrt(best), near = 1.0 - smoothstep(0.3, TREE_NUDGE_REACH, d);
    float2 away = off.xz / max(length(off.xz), 0.2);
    float2 to = 0.7 * away + 0.7 * push.xy;
    float s = TREE_NUDGE_SWING * near * push.z * lever * TreeNudgeSwing(age);
    // a bough bent sideways hangs a little lower
    return float3(to.x * s, -0.25 * abs(s), to.y * s);
}

#endif
