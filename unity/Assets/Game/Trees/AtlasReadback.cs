using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// A render target's level 0 back on the CPU without stalling the main thread: RGBA bytes as stored (an sRGB target
    /// stays encoded), row 0 at the bottom, as <c>ReadPixels</c> gives them. It owns the target and frees it once the bytes
    /// are in. Unity updates the request once a frame; a loop that ticks with no frame calls <see cref="Poll"/>.
    /// </summary>
    public sealed class AtlasReadback : IDisposable
    {
        RenderTexture _source;
        AsyncGPUReadbackRequest _request;

        /// <summary>the target's bytes, null until they are in, and for good when the read failed</summary>
        public byte[] Bytes { get; private set; }
        public bool Done => _source == null;

        public AtlasReadback(RenderTexture source)
        {
            _source = source;
            // the TextureFormat overload asks for sRGB whatever the target is (a linear colour space project)
            var format = GraphicsFormatUtility.GetGraphicsFormat(TextureFormat.RGBA32, source.sRGB);
            _request = AsyncGPUReadback.Request(source, 0, format, Take);
            // send the queued draws and the copy now, not at the next present: a loop with no frame has none
            GL.Flush();
        }

        /// <summary>the callback (while nobody polls) or a poll, whichever sees the finished request first</summary>
        void Take(AsyncGPUReadbackRequest r)
        {
            if (Done) return;
            // the request's data lives for this frame only
            if (!r.hasError) Bytes = r.GetData<byte>().ToArray();
            Free();
        }

        public void Poll()
        {
            if (Done) return;
            _request.Update();
            if (_request.done) Take(_request);
        }

        void Free()
        {
            if (Done) return;
            _source.Release();
            UnityEngine.Object.DestroyImmediate(_source);
            _source = null;
        }

        /// <summary>still pending: waits for it (a stall, only when torn down within a frame or two of the request)</summary>
        public void Dispose()
        {
            if (Done) return;
            _request.WaitForCompletion();
            Free();
        }
    }
}
