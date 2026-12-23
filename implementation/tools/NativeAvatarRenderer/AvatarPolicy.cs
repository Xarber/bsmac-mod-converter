// SPDX-License-Identifier: AGPL-3.0-only
namespace Bsmac.AvatarRendering {
    public enum TrackingSource { None, Replay, Controllers, Pointer }
    public static class AvatarPolicy {
        public static TrackingSource Select(bool replay, bool recorded, bool camera, bool stereo, bool hands) {
            if (replay) return recorded ? TrackingSource.Replay : TrackingSource.None;
            if (!camera) return TrackingSource.None;
            if (!stereo) return TrackingSource.Pointer;
            return hands ? TrackingSource.Controllers : TrackingSource.None;
        }

        public static bool Show(bool positionable, bool avatarLayer, string replayView, float distanceSquared) =>
            distanceSquared > .36f && ((positionable && avatarLayer) ||
                replayView == "BeatLeader.Replayer.StaticCameraView" ||
                replayView == "BeatLeader.Replayer.FlyingCameraView");
    }
}

namespace Bsmac.AvatarRendering {
    public class AvatarPreferences {
        public virtual bool Enabled { get; set; } = true;
        public virtual bool Menu { get; set; } = true;
        public virtual bool Gameplay { get; set; } = true;
        public virtual bool Replays { get; set; } = true;

        internal bool Allows(bool menu, bool replay) =>
            Enabled && (replay ? Replays : menu ? Menu : Gameplay);
    }
}
