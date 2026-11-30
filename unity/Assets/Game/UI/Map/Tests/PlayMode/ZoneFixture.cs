using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI.Map.Tests
{
    /// <summary>
    /// fixtures/map/&lt;pack&gt;-dropzones.json: the TS drop zones (world/DropZones.ts) and where each lands the rider
    /// (MountainView.spot), worked out in Node from the TS checkout (the PR that added it says how)
    /// </summary>
    public sealed class ZoneFixture
    {
        public sealed class Zone
        {
            public string name, kind, course;
            public double x, y, z, dropX, dropY, dropH;
            public List<string> also = new List<string>();
        }

        public readonly List<Zone> zones = new List<Zone>();

        public static ZoneFixture Load(string slug)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "map", $"{slug}-dropzones.json"));
            var o = (Dictionary<string, object>)Json.Parse(File.ReadAllText(path));
            var f = new ZoneFixture();
            foreach (Dictionary<string, object> z in (List<object>)o["zones"])
            {
                var d = (Dictionary<string, object>)z["drop"];
                var r = new Zone
                {
                    name = (string)z["name"], kind = (string)z["kind"], course = z["course"] as string,
                    x = (double)z["x"], y = (double)z["y"], z = (double)z["z"], dropX = (double)d["x"], dropY = (double)d["y"], dropH = (double)d["h"],
                };
                foreach (var a in (List<object>)z["also"]) r.also.Add((string)a);
                f.zones.Add(r);
            }
            return f;
        }
    }
}
