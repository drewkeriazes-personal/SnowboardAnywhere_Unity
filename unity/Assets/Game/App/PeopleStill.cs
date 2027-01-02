using System.Collections;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The part of <see cref="GearStill"/> that rides as each of the room's people: him standing in the room in his gear, his face
    /// from the front and the side, and the seat at the bar, the desk or the game that he has left.
    /// </summary>
    sealed class PeopleStill
    {
        const float Settle = 2.5f;
        readonly GearStill _still;
        readonly App _app;

        public PeopleStill(GearStill still, App app) => (_still, _app) = (still, app);

        public IEnumerator Visit(LocalScene scene)
        {
            var room = _app.Gear;
            room.Scene = scene;
            yield return GearStill.Watch("into the room, riding as them", _app.OpenGear, () => room.Ready);
            yield return new WaitForSecondsRealtime(Settle);
            yield return GearStill.Cost("the room on Rider v4");
            foreach (var p in RiderPeople.All)
            {
                string name = "as-" + RiderLook.Key(p.Model);
                room.Screen.Pick("outfit.model", RiderLook.Key(p.Model));
                yield return new WaitForSecondsRealtime(Settle);
                yield return _still.Shot(name);
                yield return GearStill.Cost($"the room, {name}");
                var him = new Vector3(0.25f, 1.6f, 0.45f);
                yield return _still.From(room.Stage, him + new Vector3(-0.25f, 0.05f, -0.9f), him, name + "-face");
                yield return _still.From(room.Stage, him + new Vector3(0.9f, 0.05f, -0.2f), him, name + "-side");
                yield return _still.From(room.Stage, LocalSpot.Bar.P(0.9f, 1.6f, 2.5f), LocalSpot.Bar.P(0, 1.05f, 0.2f), name + "-bar");
                yield return _still.From(room.Stage, new Vector3(0.3f, 1.9f, -2.6f), LocalSpot.Gamer.P(0, 0.4f, 0), name + "-floor");
            }
            room.Screen.Pick("outfit.model", "v4");
            yield return GearStill.Watch("out of the room, riding as them", room.Leave, () => !room.Open);
            room.Scene = null;
        }
    }
}
