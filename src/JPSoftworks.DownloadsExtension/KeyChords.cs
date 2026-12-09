// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using Windows.System;

namespace JPSoftworks.DownloadsExtension;

internal static class KeyChords
{
    internal static KeyChord BrowseFolders => KeyChordHelpers.FromModifiers(alt: true, vkey: VirtualKey.B);

    internal static KeyChord MarkAllSeen => KeyChordHelpers.FromModifiers(alt: true, shift: true, vkey: VirtualKey.S);

    internal static KeyChord ChangeView => KeyChordHelpers.FromModifiers(alt: true, vkey: VirtualKey.V);

    internal static KeyChord ShowInExplorer => KeyChordHelpers.FromModifiers(ctrl: true, shift: true, vkey: VirtualKey.E);

    internal static KeyChord CopyPath => KeyChordHelpers.FromModifiers(ctrl: true, shift: true, vkey: VirtualKey.C);

    internal static KeyChord MarkSeen => KeyChordHelpers.FromModifiers(alt: true, vkey: VirtualKey.S);

    internal static KeyChord Rename => KeyChordHelpers.FromModifiers(vkey: VirtualKey.F2);

    internal static KeyChord Move => KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.M);

    internal static KeyChord Recycle => KeyChordHelpers.FromModifiers(ctrl: true, shift: true, vkey: VirtualKey.Delete);

    internal static KeyChord ReviewKeep => KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.Right);

    internal static KeyChord ReviewSkip => KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.Left);

    internal static KeyChord ReviewOpen => KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.O);

    internal static KeyChord ReviewMove => KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.M);

    internal static KeyChord ReviewUndo => KeyChordHelpers.FromModifiers(ctrl: true, vkey: VirtualKey.Z);
}
