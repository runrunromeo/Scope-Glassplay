using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static partial class LensEffect
    {
        private struct PendingRead
        {
            public Texture Texture;
            public int Mip, X, Width, Y, Height, Frame;
            public bool Region;
            public TextureFormat Format;
            public Action<AsyncGPUReadbackRequest> Done;
        }

        private static readonly List<PendingRead> pendingReads = new List<PendingRead>();
        private static readonly List<PendingRead> sendingReads = new List<PendingRead>();
        private static bool readHooked, readFailed;

        internal static void ReadBack(CommandBuffer command, Texture texture, int mip, TextureFormat format, Action<AsyncGPUReadbackRequest> done)
        {
            Queue(new PendingRead { Texture = texture, Mip = mip, Format = format, Done = done, Frame = Time.frameCount });
        }

        internal static void ReadBackRegion(CommandBuffer command, Texture texture, int mip, int x, int width, int y, int height, TextureFormat format,
            Action<AsyncGPUReadbackRequest> done)
        {
            Queue(new PendingRead { Texture = texture, Mip = mip, X = x, Width = width, Y = y, Height = height, Region = true, Format = format, Done = done,
                Frame = Time.frameCount });
        }

        private static bool notedNoReads;

        private static void Queue(PendingRead read)
        {
            if (!notedNoReads)
            {
                notedNoReads = true;
                Plugin.Log.LogInfo("[ScopeLens][5.0] GPU read-backs cannot be started in SPT 5.0 (stripped from the game): the first one asked for (" +
                    (read.Texture != null ? read.Texture.name : "?") + ") and all later ones are skipped");
            }
            readFailed = true;
            if (readFailed || read.Texture == null || read.Done == null) return;
            if (!readHooked)
            {
                readHooked = true;
                CameraEvents500.PostRender += SendReadsAfterMain;
            }
            if (pendingReads.Count >= 64) pendingReads.RemoveAt(0);
            pendingReads.Add(read);
        }

        private static void SendReadsAfterMain(Camera camera)
        {
            if (pendingReads.Count == 0 || camera == null || camera != Camera.main) return;
            SendReads(false);
        }

        internal static void SendLateReads()
        {
            if (pendingReads.Count > 0) SendReads(true);
        }

        private static void SendReads(bool late)
        {
            sendingReads.Clear();
            int frame = Time.frameCount;
            for (int i = pendingReads.Count - 1; i >= 0; i--)
                if (!late || pendingReads[i].Frame < frame)
                {
                    sendingReads.Add(pendingReads[i]);
                    pendingReads.RemoveAt(i);
                }
            for (int i = sendingReads.Count - 1; i >= 0; i--)
            {
                PendingRead read = sendingReads[i];
                if (read.Texture == null) continue;
                try
                {
                    if (read.Region)
                        AsyncGPUReadback.Request(read.Texture, read.Mip, read.X, read.Width, read.Y, read.Height, 0, 1, read.Format, read.Done);
                    else
                        AsyncGPUReadback.Request(read.Texture, read.Mip, read.Format, read.Done);
                }
                catch (Exception error)
                {
                    readFailed = true;
                    pendingReads.Clear();
                    Plugin.Log.LogWarning("[ScopeLens] GPU read-backs stopped after an error (" + error.Message +
                        "): the light check, shape reads and shadow follow-up no longer update");
                    break;
                }
            }
            sendingReads.Clear();
        }
    }
}
