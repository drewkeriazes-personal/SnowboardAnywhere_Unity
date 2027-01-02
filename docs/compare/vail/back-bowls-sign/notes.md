# Back Bowls sign, looking over Sun Up to Blue Sky Basin

Real: Drew's own photo, capture date unknown (a screenshot, so no EXIF). It is `real-photo.jpg` on his PC only, because this repo is public. Game: [`eye-photo.jpg`](../../unity/vail/back-bowls-sign/eye-photo.jpg), the Unity still of the `photo` view at (-709.2, 513.2), 1280x956 to match the photo's shape, `weather: cirrus`, pack `vail/v27` (build 20261231T212750Z-9b61f4), 2027-01-01. The spot's other three views have no photo.

## How the view was placed

With no GPS or compass, the pose comes from the terrain. 28 points traced along the photo's skyline, the near ridge and the edge of the foreground were fitted to the Vail pack's heights, solving for position, heading, pitch, roll and FOV.

- **Fit:** 27 of the 28 points land within about 3 px of the 854 px wide photo; the other is 11 px off. The best starts agree on the position within about 5 m.
- **Position:** 19 m from the gateway, which is square to the camera's right and out of frame. This agrees with Drew saying it was taken right by the sign.
- **FOV:** 52.8 degrees, where a phone's 26 mm main camera gives 53.1. Nothing told the fit to expect that.
- **Heading:** 114.5 grid, 113.6 true. No magnetic declination is involved.
- **Roll:** the photo is tilted about 1.3 degrees. The eye camera has no roll, so the still is level.
- **Sun:** shadows in the photo put it at about 153 to 178 degrees (grid) and 35 to 40 degrees up, roughly late morning from mid February to early March. The still uses the pack's own sun, 160 and 30, which is close.

## What matches

- **Terrain shape:** the white knob on the left, the open ridge falling to the right, the bowl's near edge and the long ridge of Blue Sky Basin all sit where the photo has them.
- **Runs through the trees:** both cut runs on the left, and the two gladed openings on the Blue Sky face.
- **Far view:** snowy peaks show in the same two gaps, left of centre and far right.
- **Forest edges:** the left forest ends at the same line on the ridge.

## What doesn't

1. **Forest is too pale.** Real: near-black blue-green, on the left and across Blue Sky. Game: mid grey-green, with olive patches low on the Blue Sky face. Against the open snow in the same picture, Blue Sky's forest is 8% as bright in the photo and 23% in the game. A phone darkens shadows, so some of that gap is the camera. -> [#227](https://github.com/drewkeriazes-personal/SnowboardAnywhere_Unity/issues/227)
2. **Tree clumps on the open ridge are too thin.** Real: bushy clumps that join into dark bands low on the slope. Game: separate narrow spikes with snow between them. The trees nearest the camera on the left are also much narrower than the real spruce. -> [#813](https://github.com/drewkeriazes-personal/SnowboardAnywhere_Unity/issues/813)
3. **The foreground snow is too clean.** Real: skied out and chunky, with crossing tracks, scraped ridges and loose lumps. Game: smooth, with faint corduroy. Brightness varies by 27% of its mean in the photo's foreground and 4% in the game's. -> [#188](https://github.com/drewkeriazes-personal/SnowboardAnywhere_Unity/issues/188)
4. **The sky is too empty and too light.** Real: deep blue overhead, thin streaks, and a layered bank of cloud low over the peaks. Game: small scattered wisps, clear at the horizon, and about 2.7 times as bright overhead. `cirrus` is still the closest tag. -> [#189](https://github.com/drewkeriazes-personal/SnowboardAnywhere_Unity/issues/189)
5. **Blue Sky's glades are smaller.** The openings are in the right places, but the real ones run further down the face and show more snow. -> [#813](https://github.com/drewkeriazes-personal/SnowboardAnywhere_Unity/issues/813)

Rock: none shows in either picture. Built things: nothing in the photo to compare, since the gateway is out of frame.
