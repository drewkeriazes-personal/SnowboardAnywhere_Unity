SnowboardAnywhere spike baseline on a laptop (U-14, FEAT-406)

Needs: Windows 10 or 11, Google Chrome, Node.js 20 or later (nodejs.org, LTS installer), about 1 GB free,
mains power (plug it in, and set Windows power mode to Best performance), and nothing else open.

1. Unzip SpikeMeasureKit.zip to a folder, e.g. C:\sba-kit.
2. Copy the Vail pack into it so that C:\sba-kit\packs\vail\meta.json exists
   (from Drew's PC: C:\Users\Drew\Projects\SA_Unity\packs\vail, the whole folder, about 300 MB).
3. Open PowerShell in C:\sba-kit and run, one line at a time:
     npm install
     node unity.mjs --out results --size native
     node ts.mjs --out results --size 1920x1080
     node report.mjs results
   unity.mjs runs the Unity player fullscreen twice (about 2 minutes each: the spike as merged, then with
   TS-like shadows and tree distances). ts.mjs opens Chrome twice (first the ride, then the four views; about
   5 minutes). Do not touch the laptop or switch windows while they run.
   If the laptop's screen is 1920 x 1080, use --size 1920x1080 for unity.mjs too, so both games draw the same pixels.
4. Send back the whole results folder (zip it) and the table report.mjs printed: the .json files and the unity-*.log files.

If Chrome is not found, ts.mjs says so; install Chrome, or add --chromium after running "npx playwright-core install chromium".
If the Unity player shows only a black screen or exits at once, send unity-spike.log from the results folder.
