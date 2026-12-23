# Avatar and Xbox One Kinect findings — 2026-11-24

## Existing Camera2 configuration

The configured positionable third-person camera already has Avatar visibility set to Visible. No avatar renderer plugin was initially installed. Camera2 controls visibility; it does not itself instantiate the user's multiplayer avatar in solo play.

The current official NalulunaModAssistant catalog for 1.40.8 was inspected through its public author-hosted metadata. It lists a supporter-only NalulunaAvatars package and no AvatarsLite entry. Older community instructions referring to free Lite do not establish that a compatible package remains available today. The user has neither a package nor a subscription and explicitly declines payment.

An original free NativeAvatarRenderer is prepared under implementation/tools. It uses the installed game's AvatarSystemCollection and BeatAvatarSystem to instantiate the saved built-in avatar, supplies measured HMD/controller poses, and uses the third-person layer already recognized by Camera2. It does not download a model, randomize the avatar, modify saved avatar data, add an account, or claim full-body tracking. It safely skips scenes without the avatar services or an existing saved avatar. Compilation succeeded against the installed game assemblies; installation completed in transaction 20261124T201937894623Z; service availability and visual behavior remain pending.

## Kinect alternatives

- [Amethyst](https://github.com/KinectToVR/Amethyst) is a Windows/WinUI project; its Kinect v2 plugin depends on Microsoft's Kinect SDK. It is not a native macOS application.
- [libfreenect2-metal](https://github.com/hbmartin/libfreenect2-metal) is the strongest identified native Apple Silicon foundation for the Xbox One/Kinect v2 sensor. Its README documents a Metal depth pipeline and tested Apple Silicon support, but explicitly excludes native Kinect SDK skeleton tracking. Its supported pose-estimation route combines MediaPipe and registered depth, producing estimated joints.
- [kinect4metal](https://github.com/RESMP-DEV/kinect4metal) is another macOS-native driver foundation. Driver availability alone is not a complete calibrated VR tracker solution.
- [SlimeVR](https://docs.slimevr.dev/) is a possible non-Kinect route, with separate hardware requirements. Do not present it as a Kinect driver or assume its SteamVR path works with the native MoltenVR setup.
- [VRChat OSC trackers](https://docs.vrchat.com/docs/osc-trackers) are an application-specific receiving interface. Their existence does not prove that Beat Saber or MoltenVR receives those trackers.

No ready-to-install, verified Xbox One Kinect → skeleton tracking → calibrated MoltenVR/Beat Saber tracker pipeline was established. The gap is both pose estimation and a supported receiver/protocol, not just USB access. No tracking software, SDK, driver or new paid hardware was installed. A prototype would be a separate development task requiring real Kinect/USB testing and validation of MoltenVR's tracker ingestion interface. Camera2's VMC camera-output settings are not evidence of body-tracker input.

## Third-person desktop and replay support (0.2.0)

NativeAvatarRenderer follows BeatLeader’s priority player through the player transforms assigned by its replay manager. Missing replay poses hide the model. Desktop mode estimates hands and points the head along the mouse ray from the main camera. Stereo mode requires both controllers. These modes never write to the player rig.

Camera callbacks restrict this model to Camera2 Positionable views with the avatar layer enabled and BeatLeader static or flying views. A 60 cm head clearance protects close shots. Optional plugin member names target the local 1.40.8 installation. After updates, test a menu pointer sweep, a replay with a player change and a switch between first person and static or flying views. Confirm the face stays out of first person and Camera2 Hidden suppresses the model. Managed checks cover selection and visibility rules only.

Version 0.2.1 uses each active saber’s handle transform in gameplay. Replays resolve the saber under each selected controller to avoid following a different player. Without a saber the hand keeps its controller or desktop estimate. Compare both grips during swings and after switching replay players.

Version 0.2.2 uses MenuPlayerController.leftController and rightController for FPFC menu hands, including when VR input is disabled. The pointer still controls gaze. Check for both menu bindings in the native log, then compare the hand positions with the menu sabers.

0.2.3 selects each untracked menu controller’s visual anchor until its own pose is valid. Missing controllers use native resting coordinates relative to the tracking origin. The tracking mask reports left as bit 1 and right as bit 2.

0.2.4 supersedes the anchor check. Desktop FPFC reported valid synthetic poses for both hands. Require XR device tracking per hand and otherwise use the game’s resting coordinates (±20 cm sideways, 5 cm above the tracking floor).

0.2.5 supersedes the floor pose. Each untracked menu hand hangs beside the avatar, 28.5 cm out and 77 cm below eye level. Check that looking up or down leaves both hands beside the torso and connecting one controller takes over only that hand.

0.2.6 shifts the resting hands 15 cm back from the previous pose and rolls each mirrored hand toward the floor. Check fingertip direction and hip alignment from behind.

0.3.0 introduced separate visibility settings. Mod Settings → Native Avatar Renderer offers Render Avatar plus independent Menu, Gameplay and Replays switches. BSIPA saves each choice immediately. All default on. The master suppresses every scene without changing the others. BeatLeader replay detection takes priority over gameplay. Test the menu switch live and compare a normal song and a replay with opposite settings.

0.3.1 removes the mirrored quarter turn around torso forward from the idle grip. The old rotations composed to a signed 90° roll. Both mirrored gloves now inherit torso rotation directly. Check palms toward hips from Camera2 with controllers disconnected, then check tracking on reconnect.
