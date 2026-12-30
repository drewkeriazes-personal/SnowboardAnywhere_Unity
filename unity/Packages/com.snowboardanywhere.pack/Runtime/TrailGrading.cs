using System.Runtime.Serialization;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// meta.json `grading`: how a country marks how hard its runs are. North America (and Oceania, China, Korea) by shape, Europe
    /// green, blue, red and black, Japan green, red and black
    /// </summary>
    [JsonConverter(typeof(KnownOrUnknown))]
    public enum TrailGrading
    {
        Unknown,
        [EnumMember(Value = "north_america")] NorthAmerica,
        Europe, Japan,
    }

    public static class TrailGradings
    {
        /// <summary>
        /// the grading at a longitude and latitude, by a box round Europe and one round Japan (east of Korea), for packs that do
        /// not name theirs; North America's anywhere else, or with no place
        /// </summary>
        public static TrailGrading At(double[] lonLat)
        {
            if (lonLat == null || lonLat.Length < 2) return TrailGrading.NorthAmerica;
            bool In(double west, double east, double south, double north) =>
                lonLat[0] > west && lonLat[0] < east && lonLat[1] > south && lonLat[1] < north;
            return In(-25, 45, 34, 72) ? TrailGrading.Europe : In(129.5, 146, 30, 46) ? TrailGrading.Japan : TrailGrading.NorthAmerica;
        }
    }
}
