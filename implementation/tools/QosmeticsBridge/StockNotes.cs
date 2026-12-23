// SPDX-License-Identifier: AGPL-3.0-only
using SiraUtil.Extras;
using SiraUtil.Objects;
using SiraUtil.Objects.Beatmap;
using UnityEngine;
using Zenject;

namespace Bsmac.Qosmetics;

public static class StockNotes {
    public static void Register(DiContainer container, float size, bool pro) {
        if (!(size > 0) || float.IsInfinity(size) || Mathf.Approximately(size, 1f)) return;
        // Sira decorates a scene-local prefab once, before the pool makes copies.
        GameNoteController Note(GameNoteController note) => Scale(note, size);
        RedecoratorRegistration basic = pro ? new ProModeNoteRegistration(Note, 300)
                                           : new BasicNoteRegistration(Note, 300);
        container.RegisterRedecorator(basic);
        container.RegisterRedecorator(new BurstSliderHeadNoteRegistration(Note, 300));
        container.RegisterRedecorator(new BurstSliderNoteRegistration(note => Scale(note, size), 300));
        container.RegisterRedecorator(new BombNoteRegistration(note => Scale(note, size, "Mesh"), 300));
    }

    static T Scale<T>(T note, float size, string path = "NoteCube") where T : NoteController {
        var cube = note.transform.Find(path);
        if (!cube || note.GetComponent<StockSizeOnInit>()) return note;
        // The game overwrites localScale on pooled cut volumes. Put compensation
        // above those transforms so both their size and offset stay unchanged.
        Transform compensation = null;
        for (int i = cube.childCount - 1; i >= 0; --i) {
            var child = cube.GetChild(i);
            if (!child.name.Contains("Cuttable")) continue;
            if (!compensation) {
                compensation = new GameObject("StockHitboxSpace").transform;
                compensation.SetParent(cube, false);
                compensation.localScale = Vector3.one / size;
            }
            child.SetParent(compensation, false);
        }
        note.gameObject.AddComponent<StockSizeOnInit>().Configure(cube, size);
        return note;
    }
}

public sealed class StockSizeOnInit : MonoBehaviour, INoteControllerDidInitEvent {
    [SerializeField] Transform visual;
    [SerializeField] Vector3 original;
    [SerializeField] float factor;
    NoteController owner;
    static float lastLogged;

    internal void Configure(Transform cube, float size) {
        visual = cube;
        original = cube.localScale;
        factor = size;
    }

    [Inject]
    void Initialize() {
        owner = GetComponent<NoteController>();
        owner.didInitEvent.Add(this);
    }

    void OnDestroy() {
        if (owner) owner.didInitEvent.Remove(this);
    }

    public void HandleNoteControllerDidInit(NoteControllerBase noteController) {
        if (!visual || !owner) return;
        visual.localScale = (visual == owner.noteTransform ? Vector3.one * owner.uniformScale : original) * factor;
        if (owner is GameNoteController && lastLogged != factor) {
            lastLogged = factor;
            Debug.Log($"[StockNotes] Applied {factor} to {visual.name} at spawn, scale {visual.localScale}");
        }
    }
}
