using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>A vehicle the player can ride in (the metro, the yacht): boarding spot, seat, how to get off.</summary>
    public abstract class Rideable : MonoBehaviour
    {
        public static readonly List<Rideable> All = new List<Rideable>();

        /// <summary>True while the player is aboard.</summary>
        public bool Aboard { get; set; }

        public abstract string Title { get; }
        /// <summary>Can a player standing here get on (or start waiting for it)?</summary>
        public abstract bool CanBoardFrom(Vector3 playerPos);
        public abstract Transform Seat { get; }
        public abstract float SpeedMs { get; }
        /// <summary>Where the player steps off, or false with the reason shown to them.</summary>
        public abstract bool TryLeave(out Vector3 pos, out Quaternion rot, out string reason);
        public virtual string BoardPrompt { get { return "Press  E  to board " + Title; } }
        public virtual string RidePrompt { get { return ""; } }
        /// <summary>Ready to take the player on right now (the metro only at a platform).</summary>
        public virtual bool ReadyToBoard(Vector3 playerPos) { return true; }
        public virtual float CamScale { get { return 3f; } }
        public virtual float CamLift { get { return 3f; } }
        public virtual bool HidePlayer { get { return false; } }
        /// <summary>How much of the damage aimed at the player the vehicle soaks up (0 = none, a tank ~0.9).</summary>
        public virtual float Protection { get { return 0f; } }
        public virtual void OnBoard() { }
        public virtual void OnLeave() { }

        protected virtual void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }
    }

    /// <summary>
    /// Getting on and off rideable vehicles on foot (E). While riding, the player is parented to the
    /// vehicle's seat, the camera follows the vehicle, and the car / weapon / house controls are idle.
    /// </summary>
    public class RideSystem : MonoBehaviour
    {
        public static RideSystem Instance { get; private set; }
        public static Rideable Current { get; private set; }

        PlayerCharacterController player;
        VehicleInteraction vi;
        CarCameraController cam;
        Rideable waitingFor;
        float promptTimer;
        Renderer[] hidden;

        public void Init(PlayerCharacterController character, VehicleInteraction interaction, CarCameraController camCtrl)
        {
            Instance = this;
            player = character;
            vi = interaction;
            cam = camCtrl;
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; Current = null; }
        }

        void Update()
        {
            if (player == null || vi == null || PauseMenu.IsPaused) return;
            if (HUD.Instance != null && HUD.Instance.FullMapOpen) return;
            promptTimer -= Time.unscaledDeltaTime;

            if (Current != null)
            {
                if (promptTimer <= 0f && Current.RidePrompt.Length > 0) Prompt(Current.RidePrompt);
                if (GameInput.Down(KeyCode.E)) TryLeave();
                return;
            }

            if (!vi.IsOnFoot || vi.IsTransitioning || ServiceInteraction.ClaimsE || GameMenu.IsOpen) { waitingFor = null; return; }
            Vector3 p = player.transform.position;

            if (waitingFor != null)
            {
                if (!waitingFor.CanBoardFrom(p)) { waitingFor = null; return; }
                if (waitingFor.ReadyToBoard(p)) { Board(waitingFor); waitingFor = null; }
                else if (promptTimer <= 0f) Prompt("Waiting for the " + waitingFor.Title + "...");
                return;
            }

            Rideable near = null;
            foreach (Rideable r in Rideable.All)
                if (r != null && r.isActiveAndEnabled && r.CanBoardFrom(p)) { near = r; break; }
            if (near == null) return;
            if (promptTimer <= 0f) Prompt(near.BoardPrompt);
            if (GameInput.Down(KeyCode.E))
            {
                if (near.ReadyToBoard(p)) Board(near);
                else waitingFor = near;
            }
        }

        void Prompt(string text)
        {
            promptTimer = 0.5f;
            if (HUD.Instance != null) HUD.Instance.ShowMessage(text, 0.7f);
        }

        public void Board(Rideable r)
        {
            if (r == null || Current != null) return;
            Current = r;
            r.Aboard = true;
            GameInput.IsOnFoot = false;
            player.ControlEnabled = false;
            player.SetCollisionEnabled(false);
            player.transform.SetParent(r.Seat, false);
            player.transform.localPosition = Vector3.zero;
            player.transform.localRotation = Quaternion.identity;
            if (r.HidePlayer)
            {
                hidden = System.Array.FindAll(player.GetComponentsInChildren<Renderer>(), x => x != null && x.enabled);
                foreach (Renderer x in hidden) x.enabled = false;
            }
            if (cam != null)
            {
                cam.OnFootMode = false;
                cam.RideScale = r.CamScale;
                cam.RideLift = r.CamLift;
                cam.SetTarget(r.transform, null);
            }
            r.OnBoard();
            if (HUD.Instance != null) HUD.Instance.ShowMessage("Aboard the " + r.Title, 1.6f);
        }

        /// <summary>Puts the player off the ride at once (a crash), wherever it is.</summary>
        public void ForceLeave(Vector3 pos, Quaternion rot)
        {
            Rideable r = Current;
            if (r == null) return;
            Current = null;
            r.Aboard = false;
            if (hidden != null) { foreach (Renderer x in hidden) if (x != null) x.enabled = true; hidden = null; }
            if (cam != null) { cam.RideScale = 1f; cam.RideLift = 0f; }
            vi.PlaceOnFootAt(pos, rot);
            r.OnLeave();
        }

        public void TryLeave()
        {
            Rideable r = Current;
            if (r == null) return;
            Vector3 pos;
            Quaternion rot;
            string reason;
            if (!r.TryLeave(out pos, out rot, out reason))
            {
                if (HUD.Instance != null) HUD.Instance.ShowMessage(reason, 1.8f);
                return;
            }
            Current = null;
            r.Aboard = false;
            if (hidden != null) { foreach (Renderer x in hidden) if (x != null) x.enabled = true; hidden = null; }
            if (cam != null) { cam.RideScale = 1f; cam.RideLift = 0f; }
            vi.PlaceOnFootAt(pos, rot);
            r.OnLeave();
        }
    }
}
