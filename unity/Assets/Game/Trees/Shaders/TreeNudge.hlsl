// What a rider does to the trees he goes past. The boughs his body meets are swept aside and along, then swing back behind
// him (Kit/BoughTrail.cs keeps where he went), and the tree he touched or hit shivers (Kit/TreeShakes.cs). The chase camera
// is past a tree about a quarter of a second after he is, so the sweep and the shiver have to read while he is beside it.
// TreeSnowShed sends both; with no ride the counts are 0 and nothing moves.
#ifndef GAME_TREE_NUDGE_INCLUDED
#define GAME_TREE_NUDGE_INCLUDED

#define TREE_NUDGE_MAX 10
#define TREE_SHAKE_MAX 8
// two a point, newest first: the body's middle (Unity) and the point's age (s); the way it went (x, z) and its push, 0..1
float4 _TreeNudge[2 * TREE_NUDGE_MAX];
float _TreeNudgeN;
// two a tree: its base (x, z), the time since it began (s), its size 0..1; the way it was pushed (x, z), the contact's
// height (Unity y), how much of it is all of the tree
float4 _TreeShake[2 * TREE_SHAKE_MAX];
float _TreeShakeN;

// from the body's middle (m): his shoulders and arms push fully to the first, nothing is touched past the second
static const float TREE_NUDGE_FULL = 0.8, TREE_NUDGE_REACH = 1.7;
// the most a bough moves (m), and as a share of its length from the root: about 40 degrees
static const float TREE_NUDGE_SWING = 0.9, TREE_NUDGE_BEND = 0.75;
// the swing back: how fast it dies away (1/s) and turns (rad/s)
static const float TREE_NUDGE_DIE = 2.6, TREE_NUDGE_TURN = 8.5;
// a shiver at full size: how far a bough's tip bounces and the stem's top sways (m), how fast (rad/s), and how far up and
// down from the contact a brush carries (m)
static const float TREE_SHAKE_BOUNCE = 0.7, TREE_SHAKE_SWAY = 1.8, TREE_SHAKE_FAST = 14.0, TREE_SHAKE_SLOW = 9.0, TREE_SHAKE_ZONE = 5.0;

// each bough a little out of step with its neighbour: -1..1, smooth over a tree
float TreeBoughVary(float3 p, float3 arm)
{
    float2 way = arm.xz / max(length(arm.xz), 0.05);
    return sin(2.6 * p.y + 3.0 * way.x + 2.0 * way.y);
}

float TreeNudgeSwing(float age, float vary) { return exp(-TREE_NUDGE_DIE * age) * cos(TREE_NUDGE_TURN * (1.0 + 0.15 * vary) * age); }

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

// a bough `arm` from its root pushed by d (m): it turns about the root, so it does not stretch
float3 TreeBoughTurn(float3 arm, float3 d)
{
    float3 bent = arm + d;
    return bent * (length(arm) / max(length(bent), 1e-3)) - arm;
}

// how far (m) a bough at p moves, `arm` being the way to it from its root, by the nearest point of the trail
float3 TreeNudge(float3 p, float3 arm)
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
    float len = length(arm), near = 1.0 - smoothstep(TREE_NUDGE_FULL, TREE_NUDGE_REACH, sqrt(best));
    float s = min(TREE_NUDGE_SWING * near * push.z, TREE_NUDGE_BEND * len) * TreeNudgeSwing(age, TreeBoughVary(p, arm));
    if (len < 1e-3 || s == 0.0) return 0;
    float2 to = 0.5 * off.xz / max(length(off.xz), 0.2) + 0.85 * push.xy;
    // his body drags it down as it goes past, and it whips up behind him: the part the chase camera sees best, since a push
    // the way he goes is straight away from it
    return TreeBoughTurn(arm, float3(to.x * s, -0.7 * s, to.y * s));
}

// how far (m) a point of the tree based at o, h m tall, moves as it shivers: `rel` from the base, `arm` as above (0 on the
// trunk, which only sways)
float3 TreeShake(float3 o, float h, float3 rel, float3 arm)
{
    int n = (int)_TreeShakeN;
    for (int k = 0; k < n; k++)
    {
        float4 a = _TreeShake[2 * k], b = _TreeShake[2 * k + 1];
        float2 d = o.xz - a.xy;
        if (dot(d, d) > 0.04) continue;
        float up = saturate(rel.y / h), from = (o.y + rel.y - b.z) / TREE_SHAKE_ZONE;
        float zone = lerp(exp(-from * from), 1.0, b.w);
        float bounce = TREE_SHAKE_BOUNCE * saturate(length(arm) / 1.2) * zone * sin(TREE_SHAKE_FAST * a.z + 3.0 * TreeBoughVary(rel, arm));
        // a tall tree's stem hardly answers a rider, and a sapling leans no more than about 10 degrees
        float sway = min(TREE_SHAKE_SWAY * saturate(6.0 / h), 0.15 * h) * lerp(0.5, 1.0, b.w) * up * up * sin(TREE_SHAKE_SLOW * a.z);
        float2 side = a.w * sway * b.xy;
        return float3(side.x, 0, side.y) + TreeBoughTurn(arm, a.w * bounce * float3(0.4 * b.x, 1, 0.4 * b.y));
    }
    return 0;
}

#endif
