using System;
using System.Linq;
using Hxls.Content;
using Hxls.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Hxls.Player
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class TidewayPlayer : MonoBehaviour
    {
        [SerializeField] private TextAsset stage;
        [SerializeField] private Material surface;
        [SerializeField] private Camera view;
        private Battle battle;
        private BoardView board;
        private Label readout, prompt;
        private Button play;
        private double debt;
        private bool paused;
        private bool smoke;
        private RenderTexture preview;

        private System.Collections.IEnumerator CapturePreview()
        {
            // A hidden player can skip the regular camera pass, but still renders UI.
            view.Render();
            yield return new WaitForEndOfFrame();
            var image = new Texture2D(preview.width, preview.height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            RenderTexture.active = preview;
            image.ReadPixels(new Rect(0, 0, preview.width, preview.height), 0, 0);
            RenderTexture.active = previous;
            System.IO.Directory.CreateDirectory("local");
            System.IO.File.WriteAllBytes("local/tideway.png", image.EncodeToPNG());
            Destroy(image);
            Debug.Log("HXLS_PREVIEW");
        }

        private void Start()
        {
            Application.targetFrameRate = 60;
            smoke = Environment.GetCommandLineArgs().Contains("-hxlsSmoke");
            if (smoke) Application.runInBackground = true;
            var document = GetComponent<UIDocument>();
            if (smoke && Environment.GetCommandLineArgs().Contains("-hxlsPreview"))
            {
                // Hidden windows may not have a readable back buffer.
                preview = new RenderTexture(1080, 675, 24);
                view.enabled = false;
                view.targetTexture = preview;
                document.panelSettings.targetTexture = preview;
            }
            var root = document.rootVisualElement;
            readout = root.Q<Label>("readout");
            prompt = root.Q<Label>("prompt");
            play = root.Q<Button>("start");
            play.clicked += StartOrPause;
            root.Q<Button>("reset").clicked += ResetStage;
            ResetStage();
            root.Q<Label>("title").text = battle.Map.Title;
            if (smoke)
            {
                battle.ToggleTower(21);
                battle.ToggleTower(24);
                board.SyncTowers();
                StartOrPause();
            }
        }

        private void ResetStage()
        {
            if (board != null)
            {
                battle.Shot -= board.Fire;
                board.Dispose();
            }
            battle = new Battle(Stage.Parse(stage.text));
            board = new BoardView(battle, surface, view);
            battle.Shot += board.Fire;
            paused = false;
            debt = 0;
            Refresh();
        }

        private void StartOrPause()
        {
            if (battle.State == Phase.Planning) battle.Start();
            else if (battle.State == Phase.Running) paused = !paused;
            else { ResetStage(); return; }
            Refresh();
        }

        private void Refresh()
        {
            readout.text = $"CORE   {battle.Health}       /       STOPPED   {battle.Defeated:D2}  OF  {battle.Map.WaveSize:D2}";
            play.text = battle.State switch
            {
                Phase.Planning => "Start wave",
                Phase.Running => paused ? "Resume" : "Pause",
                _ => "Play again"
            };
            prompt.text = battle.State switch
            {
                Phase.Planning => $"Beacons  {battle.Towers.Count} / {Battle.TowerLimit}     •     Click open tiles to place or remove.",
                Phase.Running => paused ? "Paused" : $"Wave in motion     •     {battle.Spawned} deployed",
                Phase.Victory => "Route secured    /    Victory",
                _ => "Core offline    /    Try covering more bends."
            };
        }

        private void Update()
        {
            if (battle == null) return;
            if (!smoke && Keyboard.current?.rKey.wasPressedThisFrame == true) ResetStage();
            int hover = -1;
            if (battle.State == Phase.Planning && Mouse.current != null)
            {
                var mouse = Mouse.current;
                Vector2 cursor = mouse.position.ReadValue();
                var root = GetComponent<UIDocument>().rootVisualElement;
                var point = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(cursor.x, Screen.height - cursor.y));
                if (root.panel.Pick(point) is not Button)
                {
                    hover = board.Pick(cursor);
                    if (mouse.leftButton.wasPressedThisFrame && battle.ToggleTower(hover))
                    {
                        board.SyncTowers();
                        Refresh();
                    }
                }
            }
            if (battle.State == Phase.Running && !paused)
            {
                int oldHealth = battle.Health, oldKills = battle.Defeated, oldSpawned = battle.Spawned;
                debt += smoke ? 12 : Time.unscaledDeltaTime * Battle.TickRate;
                while (debt >= 1 && battle.State == Phase.Running)
                {
                    battle.Step();
                    debt--;
                }
                if (battle.State != Phase.Running || oldHealth != battle.Health ||
                    oldKills != battle.Defeated || oldSpawned != battle.Spawned) Refresh();
            }
            board.Draw(hover, (float)debt);
            if (preview != null && battle.Tick == 180)
                StartCoroutine(CapturePreview());
            if (smoke && battle.State != Phase.Running)
            {
                Debug.Log($"HXLS_SMOKE {battle.State} tick={battle.Tick} defeated={battle.Defeated} health={battle.Health}");
                Application.Quit(battle.State == Phase.Victory && battle.Tick == 393 && battle.Defeated == 8 && battle.Health == 3 ? 0 : 1);
            }
        }

        private void OnDestroy()
        {
            board?.Dispose();
            if (preview != null)
            {
                if (view != null) view.targetTexture = null;
                var document = GetComponent<UIDocument>();
                if (document != null && document.panelSettings != null)
                    document.panelSettings.targetTexture = null;
                Destroy(preview);
            }
        }
    }
}
