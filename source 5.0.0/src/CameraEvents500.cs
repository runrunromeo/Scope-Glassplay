using System;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace ScopeLensEffects
{
    internal static class CameraEvents500
    {
        private static Action<Camera> preCull, preRender, postRender;
        private static bool preCullHooked, preRenderHooked, postRenderHooked;
        private static Camera.CameraCallback preCullCallback, preRenderCallback, postRenderCallback;

        internal static event Action<Camera> PreCull
        {
            add { Hook(ref preCullHooked, ref preCullCallback, "onPreCull"); preCull += value; }
            remove { preCull -= value; }
        }

        internal static event Action<Camera> PreRender
        {
            add { Hook(ref preRenderHooked, ref preRenderCallback, "onPreRender"); preRender += value; }
            remove { preRender -= value; }
        }

        internal static event Action<Camera> PostRender
        {
            add { Hook(ref postRenderHooked, ref postRenderCallback, "onPostRender"); postRender += value; }
            remove { postRender -= value; }
        }

        private static void Hook(ref bool hooked, ref Camera.CameraCallback callback, string which)
        {
            if (hooked) return;
            hooked = true;
            Action<Camera> relay = which == "onPreCull" ? (Action<Camera>)(c => Run(ref preCull, c, which))
                : which == "onPreRender" ? (c => Run(ref preRender, c, which))
                : (Action<Camera>)(c => Run(ref postRender, c, which));
            callback = DelegateSupport.ConvertDelegate<Camera.CameraCallback>(relay);
            if (which == "onPreCull") Camera.onPreCull = Combine(Camera.onPreCull, callback);
            else if (which == "onPreRender") Camera.onPreRender = Combine(Camera.onPreRender, callback);
            else Camera.onPostRender = Combine(Camera.onPostRender, callback);
        }

        private static Camera.CameraCallback Combine(Camera.CameraCallback existing, Camera.CameraCallback added) =>
            existing == null ? added : Il2CppSystem.Delegate.Combine(existing, added).Cast<Camera.CameraCallback>();

        private static void Run(ref Action<Camera> handlers, Camera camera, string which)
        {
            Action<Camera> list = handlers;
            if (list == null) return;
            foreach (Delegate one in list.GetInvocationList())
            {
                try { ((Action<Camera>)one)(camera); }
                catch (Exception error)
                {
                    handlers -= (Action<Camera>)one;
                    Plugin.Log.LogWarning("[ScopeLens] camera " + which + " handler " + one.Method.Name + " stopped after an error: " + error.Message);
                }
            }
        }
    }
}
