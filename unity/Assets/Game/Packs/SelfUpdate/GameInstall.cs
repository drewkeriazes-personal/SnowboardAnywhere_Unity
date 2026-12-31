using System.Collections.Generic;
using System.Threading;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>the installed game on one platform: how a new version is unpacked, and how it goes in as the game quits</summary>
    public abstract class GameInstall
    {
        public UpdateFolder Folder { get; }
        /// <summary>win or mac, as the zips are named</summary>
        public abstract string Platform { get; }

        protected GameInstall(string dir) { Folder = new UpdateFolder(dir); }

        /// <summary>why this copy of the game can't update itself, or null</summary>
        public virtual string Refusal => UpdateFolder.IsLink(Folder.Dir) ? $"{UpdateFolder.Name} is a link to another folder" : null;

        /// <summary>the checked zip into the update folder, whole and ready to go in; the installed game is not touched</summary>
        public abstract void Unpack(string zip, string top, CancellationToken cancel);

        /// <summary>
        /// Last call before the game quits: what waits for that and opens the new version, with the player's own
        /// <paramref name="args"/>. Throws with the installed game as it was.
        /// </summary>
        public abstract void Restart(string version, IEnumerable<string> args);
    }
}
