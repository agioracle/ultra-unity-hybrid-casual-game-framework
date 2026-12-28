using Game.Features.Shared;
using System;
using Game.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Features.OrbitMerge
{
    // A standalone board owned entirely by OrbitTrail. No references to the previous HUD.
    // Passive view: SlideRound state is owned and supplied by the caller/controller.
    public sealed class SlideView
    {
        private readonly SlideRound _round;
        private readonly Button[] _tiles = new Button[9];
        private readonly TMP_Text[] _numbers = new TMP_Text[9];
        private readonly TMP_Text _title, _status, _advance;
        private readonly Button _undo;
        private readonly RectTransform _board;

        public SlideView(RectTransform canvas, SlideRound round, Action returnHome)
        {
            _round = round ?? throw new ArgumentNullException(nameof(round));
            _board = SampleWidgets.Box(canvas, "SlideBoard", 0, 0, 0, 0, new Color(.035f, .09f, .16f));
            _board.anchorMin = Vector2.zero;
            _board.anchorMax = Vector2.one;
            _board.gameObject.AddComponent<HCGF.UI.SafeAreaFitter>();
            _title = Label(_board, "SlideTitle", 605, 960, 61);
            Label(_board, "Goal", 488, 960, 38).text = "Arrange 1 to 8. Leave bottom right empty.";
            for (int i = 0; i < 9; i++)
            {
                int tile = i;
                _tiles[i] = Add("Slide" + i, (i % 3 - 1) * 267, (1 - i / 3) * 267,
                    246, 246, () => _round.Move(tile), out _numbers[i]);
                _numbers[i].fontSize = 94;
            }
            _status = Label(_board, "SlideStatus", -479, 980, 38);
            _undo = Add("SlideUndo", -270, -618, 242, 126, _round.Undo, out var undo);
            undo.text = "Undo";
            Add("SlideNext", 0, -618, 242, 126, () =>
            {
                if (_round.Won) _round.Next();
                else _round.Retry();
            }, out _advance);
            Add("SlideHome", 270, -618, 242, 126, returnHome, out var home);
            home.text = "Merge";
            Draw();
        }

        private static TMP_Text Label(Transform parent, string name, float y, float width, float size)
        {
            var label = SampleWidgets.Label(parent, name, TMP_Settings.defaultFontAsset, y, width, 120);
            label.fontSize = size;
            return label;
        }

        private Button Add(string name, int x, int y, int width, int height, Action action, out TMP_Text label)
        {
            var rect = SampleWidgets.Box(_board, name, x, y, width, height, new Color(.12f, .25f, .38f));
            label = Label(rect, "Text", 0, width, 42);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.onClick.AddListener(() => { action(); if (_board) Draw(); });
            return button;
        }

        private void Draw()
        {
            _title.text = $"Slide   /   Stage {_round.Stage} of 3";
            for (int i = 0; i < 9; i++)
            {
                int value = _round[i];
                _numbers[i].text = value == 0 ? "" : value.ToString();
                _tiles[i].interactable = _round.CanMove(i);
                _tiles[i].image.color = value == 0 ? new Color(.05f, .13f, .2f) :
                    value == i + 1 ? new Color(.04f, .46f, .4f) : new Color(.23f, .34f, .62f);
            }
            int left = _round.Budget - _round.Moves;
            _status.text = _round.Won ? (_round.Stage == 3 ? "All three solved!" : "Solved! Next stage ready.") :
                _round.Failed ? "Out of moves. Undo or retry." :
                $"Tap beside the gap   /   {left} {(left == 1 ? "move" : "moves")} left";
            _undo.interactable = !_round.Won && _round.Moves > 0;
            _advance.text = !_round.Won ? "Retry" : _round.Stage == 3 ? "Replay" : "Next";
        }
    }
}
