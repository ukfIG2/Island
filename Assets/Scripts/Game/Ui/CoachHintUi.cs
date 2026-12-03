using UnityEngine;
using UnityEngine.UI;

namespace ResortEmpire.Game.Ui
{
    // CAM-55: the coach hint panel. A small gold-framed panel with the hint, "Got it" and "Skip tutorial", and an arrow
    // toward what the hint names. Never a modal: only its two buttons take taps, so the island and the panels under it
    // stay usable, and the wave keeps running. CoachHints decides what shows; this only draws it.
    public sealed class CoachHintUi
    {
        enum Spot { AboveStart, BesideWavePanel, BesideResult }

        readonly CoachHints _hints;
        readonly GameObject _root;
        readonly RectTransform _rect;
        readonly Text _text;
        readonly RectTransform _arrow;

        public GameObject Root => _root;
        public bool Showing => _root.activeSelf;

        public CoachHintUi(Transform canvas, CoachHints hints)
        {
            _hints = hints;
            var frame = UiFactory.PanelImage(canvas, "CoachHint", UiFactory.Premium);
            frame.raycastTarget = false;
            _root = frame.gameObject;
            _rect = (RectTransform)_root.transform;
            var inner = UiFactory.PanelImage(_root.transform, "Inner", UiFactory.Panel);
            inner.raycastTarget = false;
            UiFactory.Place(inner.gameObject, Vector2.zero, Vector2.one, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            _text = UiFactory.Label(inner.transform, "Text", "", 24, UiFactory.Cream, TextAnchor.UpperLeft);
            UiFactory.Place(_text.gameObject, Vector2.zero, Vector2.one, new Vector2(20f, 70f), new Vector2(-20f, -16f));
            _text.horizontalOverflow = HorizontalWrapMode.Wrap;

            var gotIt = UiFactory.TextButton(inner.transform, "GotIt", "Got it", 24, UiFactory.Positive, UiFactory.Cream, OnGotIt);
            UiFactory.PlaceFixed(gotIt.gameObject, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-14f, 12f), new Vector2(150f, 48f));
            var skip = UiFactory.TextButton(inner.transform, "SkipTutorial", "Skip tutorial", 20, UiFactory.PanelShade, UiFactory.CreamDim, OnSkip);
            UiFactory.PlaceFixed(skip.gameObject, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 12f), new Vector2(170f, 48f));

            _arrow = UiFactory.Icon(_root.transform, "Pointer", UiFactory.Arrow, UiFactory.Premium).rectTransform;
            _root.SetActive(false);
        }

        // Shows the current hint unless something covers its place: a menu, a card, the Worker sheet.
        public void Refresh(bool suppressed)
        {
            var hint = _hints.Current;
            bool show = hint.HasValue && !suppressed;
            if (_root.activeSelf != show) _root.SetActive(show);
            if (!show) return;
            _text.text = CoachHints.Text(hint.Value);
            Place(hint.Value == CoachHint.StartWave ? Spot.AboveStart
                : hint.Value == CoachHint.Result ? Spot.BesideResult
                : Spot.BesideWavePanel);
        }

        void OnGotIt()
        {
            _hints.GotIt();
            Refresh(false);
        }

        void OnSkip()
        {
            _hints.Skip();
            Refresh(false);
        }

        // Places on the 1920 x 1080 reference canvas:
        //  - AboveStart: over START WAVE (460 x 110, 36 from the bottom); the arrow points down at it.
        //  - BesideWavePanel: left of the wave panel (520 wide, 12 from the right, 96 from the top); the arrow points at it.
        //  - BesideResult: right of the Wave Complete card (1040 wide, centred); the arrow points left at it.
        void Place(Spot spot)
        {
            switch (spot)
            {
                case Spot.AboveStart:
                    SetRect(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 196f), new Vector2(520f, 180f));
                    SetArrow(new Vector2(0.5f, 0f), new Vector2(0f, -24f), -90f);
                    break;
                case Spot.BesideWavePanel:
                    SetRect(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-560f, -110f), new Vector2(420f, 210f));
                    SetArrow(new Vector2(1f, 0.5f), new Vector2(24f, 0f), 0f);
                    break;
                default:
                    SetRect(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(390f, 230f));
                    SetArrow(new Vector2(0f, 0.5f), new Vector2(-24f, 0f), 180f);
                    break;
            }
        }

        void SetRect(Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            _rect.anchorMin = anchor;
            _rect.anchorMax = anchor;
            _rect.pivot = pivot;
            _rect.anchoredPosition = pos;
            _rect.sizeDelta = size;
        }

        void SetArrow(Vector2 anchor, Vector2 pos, float angle)
        {
            _arrow.anchorMin = anchor;
            _arrow.anchorMax = anchor;
            _arrow.pivot = new Vector2(0.5f, 0.5f);
            _arrow.anchoredPosition = pos;
            _arrow.sizeDelta = new Vector2(44f, 44f);
            _arrow.localEulerAngles = new Vector3(0f, 0f, angle);
        }
    }
}
