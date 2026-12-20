// The rider's clothes in the wind of its own speed: the cloth's lee side billows off what it covers and ripples, and the
// side facing the wind lies flat. Each vertex moves along its own outward normal by the sway mask (the colour stream's
// R: 1 at the hem, cuffs and hood, the whole top's share on the jacket, 0 at the attachments and on anything unmarked)
// times the flap RiderView works out from the speed and the fit, at most the cloth's reach (the stream's A, m: how far
// that cloth may stand off the body, RiderRig.Reach; negative on the inside of a garment's shell, whose normal faces the
// body, so it moves out with the face over it). Both come from WindTune, so the shader holds no tuning. Moving
// out along the normal never takes cloth into what it covers, and a tube (a sleeve, a leg) only fattens on its lee side
// by up to its reach, so it never flares toward its end or slides off the arm. The same function runs in every pass that
// draws the rider (lit, shadow, depth, depth normals), so the shadow and the screen-space occlusion move with the cloth.
// The wave's phase is in object space, so the ripples stay on the body as it turns and keep their precision far from
// the pack origin.
#ifndef SNOWBOARDANYWHERE_RIDER_WIND
#define SNOWBOARDANYWHERE_RIDER_WIND

// xyz: downwind (world, against the rider's velocity) times the full flap (m); w: the wave's phase, the view's own clock
// times the rate, so a still draws the same flutter every run. RiderSnow reads the global RiderView sets; a ghost's
// material declares its own in its per-material buffer (define RIDER_WIND_PER_MATERIAL before including) so the SRP
// Batcher keeps batching it.
#ifndef RIDER_WIND_PER_MATERIAL
float4 _RiderWind;
// each hand's fist (world xyz, w its pin radius, m; 0 for none): a hand resting on the cloth (on the back, a knee, a grab)
// holds it still under it, fading back to the full flap at twice the radius
float4 _RiderHandL;
float4 _RiderHandR;
#endif

// 1 away from both hands, 0 under one
float RiderHandPin(float3 positionWS, float4 hand)
{
    return hand.w > 0.0 ? smoothstep(hand.w, 2.0 * hand.w, distance(positionWS, hand.xyz)) : 1.0;
}

// `positionOS` moved by the wind: `mask` (0..1) of the full flap, at most |`reach`| (m), out along the normal (against
// it when `reach` is negative). The billow is the lee share of
// the normal (0 facing the wind, 1 facing downwind) times two sines at unrelated rates, from none to all of it, which
// read as gusts rippling along the cloth. Never down in the world, as the deck and the snow are below the rider.
float3 RiderWindOffset(float3 positionOS, float3 normalOS, float mask, float reach)
{
    float full = length(_RiderWind.xyz);
    float3 ws = TransformObjectToWorld(positionOS);
    float amp = min(full * saturate(mask), abs(reach)) * RiderHandPin(ws, _RiderHandL) * RiderHandPin(ws, _RiderHandR);
    if (amp <= 0.0) return positionOS;
    float3 dir = _RiderWind.xyz / full;
    float3 n = TransformObjectToWorldNormal(normalOS) * (reach < 0.0 ? -1.0 : 1.0);
    float t = _RiderWind.w;
    float flap = 0.7 * sin(dot(positionOS, float3(9.1, 5.3, 7.7)) + t * 13.0)
               + 0.3 * sin(dot(positionOS, float3(-6.1, 11.9, 3.7)) + t * 21.7);
    float3 off = amp * (0.5 + 0.5 * dot(n, dir)) * (0.5 + 0.5 * flap) * n;
    off.y = max(off.y, 0.0);
    return positionOS + TransformWorldToObjectDir(off, false);
}

#endif
