// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Linq;
using System.Threading.Tasks;
using BeatSaber.AvatarCore;
using IPA;
using IPA.Config.Stores;
using SiraUtil.Zenject;
using UnityEngine;
using UnityEngine.XR;
using Zenject;

namespace Bsmac.AvatarRendering {
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed partial class Plugin {
        internal static IPA.Logging.Logger Log;
        [Init]
        public Plugin(IPA.Logging.Logger logger, Zenjector zenjector, IPA.Config.Config config) {
            Log = logger;
            Options = config.Generated<AvatarPreferences>();
            zenjector.Install<MenuRendererInstaller>(Location.Menu);
            zenjector.Install<RendererInstaller>(Location.Player);
        }

    }

    public sealed class MenuRendererInstaller : Installer {
        public override void InstallBindings() => Container.BindInterfacesTo<RendererService>().AsSingle().WithArguments(true);
    }

    public sealed class RendererInstaller : Installer {
        public override void InstallBindings() => Container.BindInterfacesTo<RendererService>().AsSingle().WithArguments(false);
    }

    public sealed class RendererService : IInitializable, IDisposable {
        readonly DiContainer container;
        GameObject host;
        bool disposed;
        readonly bool menuScene;
        public RendererService(DiContainer container, bool menuScene) {
            this.container = container;
            this.menuScene = menuScene;
        }
        public void Initialize() { _ = Load(); }
        async Task Load() {
            try {
                var collection = container.TryResolve<AvatarSystemCollection>();
                if (collection == null) { Plugin.Log.Warn("Built-in avatar services are unavailable in this scene; renderer skipped safely."); return; }
                var system = collection.GetAvatarSystem("BeatAvatarSystem");
                if (system == null || system.typeIdentifier.value != "BeatAvatarSystem") {
                    Plugin.Log.Warn("Built-in BeatAvatarSystem not found; no substitute model selected."); return;
                }
                if (!await system.avatarCreated) {
                    Plugin.Log.Warn("No saved built-in avatar is available; choose your avatar in the game's avatar editor first."); return;
                }
                var visual = await collection.GetMultiplayerAvatarsData("BeatAvatarSystem");
                if (disposed) return;
                var avatar = await system.InstantiateAvatar(AvatarDisplayContext.MultiplayerGameplay, 0, container);
                if (avatar == null) { Plugin.Log.Warn("Built-in avatar prefab did not load."); return; }
                if (disposed) { UnityEngine.Object.Destroy(avatar.gameObject); return; }
                host = new GameObject("Bsmac Native Avatar Renderer");
                avatar.transform.SetParent(host.transform, false);
                avatar.transform.localPosition = Vector3.zero;
                avatar.transform.localRotation = Quaternion.identity;
                foreach (var child in host.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 3;
                var tracking = host.AddComponent<LiveAvatarTracking>();
                tracking.MenuScene = menuScene;
                tracking.Visual = visual;
                avatar.SetVisualDataProvider(tracking);
                avatar.SetPoseDataProvider(tracking);
                avatar.SetLightColor(Color.white);
                tracking.Model = avatar.gameObject;
                tracking.Model.SetActive(false);
                Plugin.Log.Info("Loaded the saved built-in avatar on the third-person layer. Waiting for replay, FPFC or VR poses.");
            } catch (Exception error) {
                Plugin.Log.Error("Built-in avatar renderer could not initialize: " + error);
                Dispose();
            }
        }
        public void Dispose() { disposed = true; if (host != null) UnityEngine.Object.Destroy(host); }
    }

    public sealed class LiveAvatarTracking : MonoBehaviour, IAvatarPoseDataProvider, IAvatarVisualDataProvider {
        internal MultiplayerAvatarsData Visual;
        internal GameObject Model;
        internal bool MenuScene;
        bool Allowed => Plugin.Options.Allows(MenuScene, spectator.Replay);
        Camera head;
        VRController left, right;
        float nextSearch;
        public AvatarPoseData currentPose { get; private set; }
        public MultiplayerAvatarsData avatarsData => Visual;
        public event Action<AvatarPoseData> poseDidChangeEvent;
        readonly Spectator spectator = new Spectator();
        Renderer[] meshes = Array.Empty<Renderer>();
        TrackingSource source;
        Vector3 eyes;
        Camera lastVisible;
        int menuState = -1;
        static bool Tracked(VRController controller, XRNode node) {
            if (controller == null || !controller.poseValid) return false;
            var device = InputDevices.GetDeviceAtXRNode(node);
            return device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked;
        }
        static Pose MenuGrip(VRController controller, bool tracked, float side, Pose torso) {
            if (tracked) return World(controller.transform);
            var offset = new Vector3(side * .285f, -.77f, -.105f);
            return new Pose(torso.position + torso.rotation * offset,
                torso.rotation * Quaternion.AngleAxis(-side * 90f, Vector3.up) *
                Quaternion.AngleAxis(side * 90f, Vector3.forward) * Quaternion.Euler(90f, 0f, 0f));
        }
        SaberManager sabers;
        MenuPlayerController menu;
        readonly Grip leftGrip = new Grip(), rightGrip = new Grip();

        sealed class Grip {
            static readonly System.Reflection.FieldInfo handle = typeof(Saber).GetField("_handleTransform",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Transform controller, anchor;
            Saber saber;
            public Pose Follow(Transform recorded, Saber live, Pose fallback) {
                // A replay can switch between separate sets of cloned controllers.
                if (controller != recorded || saber == null || (recorded == null && saber != live)) {
                    controller = recorded;
                    saber = recorded != null ? recorded.GetComponentInChildren<Saber>(true) : live;
                    anchor = saber == null ? null : handle?.GetValue(saber) as Transform;
                }
                if (saber == null || !saber.gameObject.activeInHierarchy) return fallback;
                if (anchor != null) return World(anchor);
                return new Pose(saber.handlePos, saber.transform.rotation);
            }
        }
        void OnEnable() {
            Camera.onPreCull += BeforeCamera;
            Camera.onPostRender += AfterCamera;
        }
        void OnDisable() {
            Camera.onPreCull -= BeforeCamera;
            Camera.onPostRender -= AfterCamera;
            SetVisible(false, 3);
        }
        void SetVisible(bool show, int layer) {
            foreach (var mesh in meshes) {
                if (mesh == null) continue;
                mesh.forceRenderingOff = !show;
                if (mesh.gameObject.layer != layer) mesh.gameObject.layer = layer;
            }
        }
        void BeforeCamera(Camera c) {
            if (!Allowed || source == TrackingSource.None || Model == null) return;
            var view = source == TrackingSource.Replay ? spectator.ReplayView(c) : null;
            bool layer = (c.cullingMask & 8) != 0;
            bool show = c != head && !c.stereoEnabled && AvatarPolicy.Show(spectator.Positionable(c),
                layer, view, (eyes - c.transform.position).sqrMagnitude);
            // Change only our own meshes when the replay camera excludes the avatar layer.
            SetVisible(show, show && !layer ? 0 : 3);
            if (show && lastVisible == null) {
                lastVisible = c;
                Plugin.Log.Info($"Third-person avatar enabled for {c.name} ({source}, {meshes.Length} renderers).");
            }
        }
        void AfterCamera(Camera c) => SetVisible(false, 3);

        static Pose World(Transform t) => new Pose(t.position, t.rotation);
        static Pose Pointer(Camera camera) {
            var t = camera.transform;
            var mouse = Input.mousePosition;
            var direction = camera.pixelRect.Contains(mouse) ? camera.ScreenPointToRay(mouse).direction : t.forward;
            return new Pose(t.position, Quaternion.LookRotation(direction, t.up));
        }
        void LateUpdate() {
            if (Model == null) return;
            if (Time.unscaledTime >= nextSearch) {
                nextSearch = Time.unscaledTime + 1f;
                spectator.Refresh();
                if (!spectator.Replay) {
                    if (sabers == null) sabers = FindObjectOfType<SaberManager>();
                    if (sabers == null && menu == null) menu = FindObjectOfType<MenuPlayerController>();
                }
                head = Camera.main;
                if (head == null || head.name == "ReplayerViewCamera")
                    head = FindObjectsOfType<Camera>().FirstOrDefault(c => c.isActiveAndEnabled &&
                        (c.name == "MainCamera" || c.name == "MenuMainCamera"));
                if (head != null && head.stereoEnabled) {
                    var controllers = FindObjectsOfType<VRController>().Where(c => c.isActiveAndEnabled).ToArray();
                    left = controllers.FirstOrDefault(c => c.node == XRNode.LeftHand);
                    right = controllers.FirstOrDefault(c => c.node == XRNode.RightHand);
                }
                meshes = Model.GetComponentsInChildren<Renderer>(true);
                SetVisible(false, 3);
            }
            if (!Allowed) {
                if (Model.activeSelf) Model.SetActive(false);
                source = TrackingSource.None;
                return;
            }
            bool recorded = spectator.Recorded(out var h, out var l, out var r);
            var next = AvatarPolicy.Select(spectator.Replay, recorded, head != null && head.isActiveAndEnabled,
                head != null && head.stereoEnabled, menu != null || (left != null && left.isActiveAndEnabled && right != null && right.isActiveAndEnabled));
            if (next != source) {
                lastVisible = null;
                source = next;
                Plugin.Log.Info("Avatar pose source " + source);
            }
            bool tracked = source != TrackingSource.None;
            if (Model.activeSelf != tracked) Model.SetActive(tracked);
            if (!tracked) return;
            Pose face, a, b;
            if (recorded) {
                face = World(h);
                a = World(l);
                b = World(r);
            } else if (source == TrackingSource.Controllers) {
                face = World(head.transform);
                a = left != null ? World(left.transform) : face;
                b = right != null ? World(right.transform) : face;
            } else {
                face = Pointer(head);
                var body = Quaternion.Euler(0, head.transform.eulerAngles.y, 0);
                a = new Pose(face.position + body * new Vector3(-.25f, -.58f, .14f), body * Quaternion.Euler(65, 0, 0));
                b = new Pose(face.position + body * new Vector3(.2f, -.24f, 0) +
                    face.rotation * Vector3.forward * .42f, face.rotation);
            }
            if (!recorded && sabers == null && menu != null) {
                var ml = menu.leftController;
                var mr = menu.rightController;
                // Match the native torso yaw without swinging the hands up with the pointer.
                var torso = new Pose(face.position, Quaternion.Euler(0, face.rotation.eulerAngles.y, 0));
                bool lt = Tracked(ml, XRNode.LeftHand);
                bool rt = Tracked(mr, XRNode.RightHand);
                a = MenuGrip(ml, lt, -1, torso);
                b = MenuGrip(mr, rt, 1, torso);
                int state = (lt ? 1 : 0) | (rt ? 2 : 0);
                if (menuState != state) {
                    menuState = state;
                    Plugin.Log.Info($"Menu grip tracking mask {state}, untracked hands resting beside torso.");
                }
            }
            if (recorded || sabers != null) {
                a = leftGrip.Follow(l, recorded ? null : sabers.leftSaber, a);
                b = rightGrip.Follow(r, recorded ? null : sabers.rightSaber, b);
            }
            eyes = face.position;
            currentPose = new AvatarPoseData(face, a, b);
            poseDidChangeEvent?.Invoke(currentPose);
        }
    }
}
