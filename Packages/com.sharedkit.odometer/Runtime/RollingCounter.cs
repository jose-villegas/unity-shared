using System;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace Shared.Odometer
{
    [RequireComponent(typeof(TMP_Text))]
    public class RollingCounter : MonoBehaviour
    {
        [SerializeField, Min(0.001f)] private float _rollDuration = 0.15f;
        [SerializeField, Min(0.001f)] private float _smoothTime = 0.4f;
        [SerializeField, Min(1)] private float _digitRollScale = 2;
        [SerializeField, Range(0.1f, 2f)] private float _rollHeight = 1;
        [SerializeField] private bool _useThousandsSeparator;
        [SerializeField] private float _monospaceWidth;
        private readonly char[] _buffer = new char[64];
        private readonly float[] _progress = new float[10];
        private TMP_Text _text;
        private TMP_MeshInfo[] _mesh;
        private int _prefix;
        private int _target;
        private int _displayed;
        private double _value;
        private float _velocity;
        private int _direction;
        private bool _hasValue;
        private bool _active;

        protected void Awake()
        {
            Initialize();
        }

        protected void Update()
        {
            if (!_active)
            {
                return;
            }

            var delta = Time.unscaledDeltaTime;
            // Damp the distance so adjacent integers above the float precision limit stay distinct.
            var difference = _target - _value;
            var remaining = Mathf.SmoothDamp((float)difference, 0, ref _velocity, _smoothTime,
                Mathf.Infinity, delta);
            _value = Math.Clamp(_target - (double)remaining, int.MinValue, int.MaxValue);
            var next = (int)Math.Round(_value);
            if (next != _displayed)
            {
                ChangeDigits(next);
            }
            if (!Advance(delta) && next == _target)
            {
                Finish();
                return;
            }
            if (_mesh != null)
            {
                Roll();
            }
        }

        protected void OnDisable()
        {
            if (_active)
            {
                Finish();
            }
        }

        public void SetThousands(int value)
        {
            Initialize();
            if (_hasValue && value == _target)
            {
                return;
            }
            if (Math.Sign(_target - _value) != Math.Sign(value - _value))
            {
                _velocity = 0;
            }
            _target = value;
            if (!_hasValue || !isActiveAndEnabled)
            {
                _hasValue = true;
                Finish();
                return;
            }
            _active = true;
        }

        public void ShowPlaceholder(string placeholder)
        {
            Initialize();
            _active = _hasValue = false;
            _mesh = null;
            _velocity = 0;
            _text.text = placeholder;
        }

        private void Initialize()
        {
            if (_text != null)
            {
                return;
            }
            _text = GetComponent<TMP_Text>();
            if (_monospaceWidth > 0)
            {
                var tag = string.Format(CultureInfo.InvariantCulture, "<mspace={0:0.###}>", _monospaceWidth);
                _prefix = tag.Length;
                tag.CopyTo(0, _buffer, 0, _prefix);
            }
        }

        private void Finish()
        {
            _active = false;
            _velocity = 0;
            _value = _displayed = _target;
            Array.Fill(_progress, 1f);
            _mesh = null;
            Write();
        }

        private void Write()
        {
            var length = CounterFormat.Write(_displayed, _buffer, _useThousandsSeparator, _prefix);
            _text.SetCharArray(_buffer, 0, _prefix + length);
            if (_text.isActiveAndEnabled)
            {
                _text.ForceMeshUpdate();
            }
        }

        private void ChangeDigits(int next)
        {
            _direction = next.CompareTo(_displayed);
            var a = Math.Abs((long)next);
            var b = Math.Abs((long)_displayed);
            for (var i = 0; i < _progress.Length; i++)
            {
                if (a % 10 != b % 10 && _progress[i] >= 1)
                {
                    _progress[i] = 0;
                }
                a /= 10;
                b /= 10;
            }
            _displayed = next;
            Write();
            _mesh = _text.textInfo.CopyMeshInfoVertexData();
        }

        private bool Advance(float delta)
        {
            var moving = false;
            var duration = Mathf.Max(0.001f, _rollDuration);
            for (var i = 0; i < _progress.Length; i++)
            {
                _progress[i] = Mathf.Min(1, _progress[i] + delta / duration);
                moving |= _progress[i] < 1;
                duration = Mathf.Min(0.5f, duration * _digitRollScale);
            }
            return moving;
        }

        private void Roll()
        {
            var info = _text.textInfo;
            var height = info.lineCount > 0 ? info.lineInfo[0].lineHeight : _text.fontSize;
            var place = 0;
            for (var i = info.characterCount - 1; i >= 0 && place < _progress.Length; i--)
            {
                var character = info.characterInfo[i];
                if (!character.isVisible || !char.IsDigit(character.character))
                {
                    continue;
                }
                var pose = new DrumPose(_direction * (1 - _progress[place++]));
                var material = character.materialReferenceIndex;
                var source = _mesh[material];
                var destination = info.meshInfo[material];
                var first = character.vertexIndex;
                var center = (source.vertices[first].y + source.vertices[first + 1].y) * 0.5f;
                for (var v = first; v < first + 4; v++)
                {
                    var point = source.vertices[v];
                    point.y = center + (point.y - center) * pose.Height - height * _rollHeight * pose.Offset;
                    destination.vertices[v] = point;
                    destination.colors32[v].a = (byte)(source.colors32[v].a * pose.Opacity);
                }
            }
            _text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
        }
    }
}
