using System;
using NUnit.Framework;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.UI.Tests
{
    /// <summary>
    /// Bindings.KeyNames is a copy of the Input System's Key names so the binding paths test in dotnet; this checks the copy
    /// against the real enum, so an Input System upgrade that moves a key fails here.
    /// </summary>
    public sealed class KeyNamesTests : InputTestFixture
    {
        [Test]
        public void TheTableIsTheKeyEnumUpToImeSelected()
        {
#pragma warning disable CS0618 // IMESelected is obsolete, but it is still where the keys with no KeyboardEvent.code begin
            Assert.AreEqual((int)Key.IMESelected, Bindings.KeyNames.Length);
#pragma warning restore CS0618
            for (int i = 0; i < Bindings.KeyNames.Length; i++)
                Assert.AreEqual(i, (int)(Key)Enum.Parse(typeof(Key), Bindings.KeyNames[i]), Bindings.KeyNames[i]);
        }

        [Test]
        public void EveryKeyPathNamesAKeyboardControl()
        {
            var kb = InputSystem.AddDevice<Keyboard>();
            for (int i = 1; i < Bindings.KeyNames.Length; i++)
            {
                string path = Bindings.KeyPath(Bindings.Code(i));
                Assert.AreEqual(kb[(Key)i], kb[path.Substring("<Keyboard>/".Length)], path);
            }
        }
    }
}
