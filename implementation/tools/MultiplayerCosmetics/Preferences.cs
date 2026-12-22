// SPDX-License-Identifier: AGPL-3.0-only
using System;

namespace MultiplayerCosmetics {
    [Flags]
    internal enum RemoteKind {
        None = 0, Blocks = 1, Bombs = 2, Sabers = 4, Walls = 8
    }

    // Public virtual properties retain the existing BSIPA config keys.
    public class Preferences {
        public virtual bool Enabled { get; set; } = true;
        public virtual bool Blocks { get; set; } = true;
        public virtual bool Bombs { get; set; } = true;
        public virtual bool Sabers { get; set; } = true;
        public virtual bool Walls { get; set; } = true;
        public virtual bool DesktopTyping { get; set; } = true;

        internal RemoteKind Active() => !Enabled ? RemoteKind.None :
            (Blocks ? RemoteKind.Blocks : 0) |
            (Bombs ? RemoteKind.Bombs : 0) |
            (Sabers ? RemoteKind.Sabers : 0) |
            (Walls ? RemoteKind.Walls : 0);

        internal bool Allows(RemoteKind kind) => (Active() & kind) != 0;
    }
}
