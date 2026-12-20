using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Hxls.Player
{
    // Process-wide resources belong to the scene lifetime, never to an individual trial.
    internal sealed class PlayerLifetime : IDisposable
    {
        private enum QuitState { Idle, Queued, Exiting }
        private QuitState quit;
        private UIDocument document;
        private Camera view;
        private RenderTexture preview;
        private Font font;
        public bool Smoke { get; private set; }
        public bool StudioSmoke { get; private set; }
        public bool Preview => preview != null;

        public DraftLibrary Start(UIDocument ui, Camera camera, string bundledPack)
        {
            document = ui;
            view = camera;
            Application.targetFrameRate = 60;
            var args = Environment.GetCommandLineArgs();
            Smoke = args.Contains("-hxlsSmoke");
            StudioSmoke = args.Contains("-hxlsStudioSmoke");
            bool testing = Smoke || StudioSmoke;
            if (testing) Application.runInBackground = true;
            if (testing && args.Contains("-hxlsPreview"))
            {
                preview = new RenderTexture(Screen.width, Screen.height, 24);
                view.enabled = false;
                view.targetTexture = preview;
                document.panelSettings.targetTexture = preview;
            }

            var root = ui.rootVisualElement;
            // Author notes can be Chinese even when system instructions use English.
            bool english = args.Contains("-hxlsEnglish");
            font = PlayerText.Configure(english ? root.Q("lesson-task") : root, false);
            if (english) PlayerText.Configure(root, true);
            string storage = testing ? Path.Combine(Application.temporaryCachePath,
                "hx-studio-" + Guid.NewGuid().ToString("N")) : Application.persistentDataPath;
            return new DraftLibrary(storage, Path.GetDirectoryName(Application.dataPath), bundledPack);
        }

        // Defer WM_CLOSE to the next player loop to avoid native accessibility teardown in the callback.
        public bool RequestQuit(StageStudio studio, Action returnToStudio)
        {
            if (quit == QuitState.Exiting) return true;
            if (quit == QuitState.Idle && studio.CanQuit(returnToStudio, QueueQuit)) QueueQuit();
            return false;
        }

        private void QueueQuit()
        {
            quit = QuitState.Queued;
            Application.runInBackground = true;
        }

        public bool TakeQuitRequest()
        {
            if (quit != QuitState.Queued) return false;
            quit = QuitState.Exiting;
            return true;
        }

        public IEnumerator CapturePreview(string name)
        {
            view.Render();
            yield return new WaitForEndOfFrame();
            var image = new Texture2D(preview.width, preview.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = preview;
                image.ReadPixels(new Rect(0, 0, preview.width, preview.height), 0, 0);
                image.Apply();
                Directory.CreateDirectory("local");
                File.WriteAllBytes("local/" + name + ".png", image.EncodeToPNG());
                Debug.Log("HXLS_PREVIEW " + name);
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }

        public void Dispose()
        {
            if (font != null) Object.Destroy(font);
            if (preview == null) return;
            if (view != null) view.targetTexture = null;
            if (document != null && document.panelSettings != null)
                document.panelSettings.targetTexture = null;
            Object.Destroy(preview);
        }
    }
}
