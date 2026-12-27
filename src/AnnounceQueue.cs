using System.Collections.Generic;

namespace CoastalHordeSurvival
{
    /// <summary>Очередь сообщений: важное не перекрывают другие. Без обращений к игре.</summary>
    public sealed class AnnounceQueue
    {
        public const float StaleSeconds = 8f;
        private const int Max = 6;

        private struct Item { public string Text; public float Seconds; public bool Important; public float At; }

        private readonly List<Item> _waiting = new List<Item>();
        private float _busyUntil = -1f;
        private bool _busyImportant;

        public void Clear()
        {
            _waiting.Clear();
            _busyUntil = -1f;
            _busyImportant = false;
        }

        /// <summary>Возвращает true, если сообщение надо показать сразу.</summary>
        public bool Push(string text, float seconds, bool important, float now)
        {
            if (now < _busyUntil && (important || _busyImportant || _waiting.Count > 0))
            {
                if (_waiting.Count >= Max)
                {
                    int drop = _waiting.FindIndex(i => !i.Important);
                    if (drop >= 0) _waiting.RemoveAt(drop);
                    else if (!important) return false;
                }
                _waiting.Add(new Item { Text = text, Seconds = seconds, Important = important, At = now });
                return false;
            }
            _busyUntil = now + seconds;
            _busyImportant = important;
            return true;
        }

        /// <summary>Следующее сообщение, когда предыдущее догорело. Обычные за это время устаревают.</summary>
        public bool TryNext(float now, out string text, out float seconds)
        {
            text = null;
            seconds = 0f;
            if (now < _busyUntil) return false;
            _waiting.RemoveAll(i => !i.Important && now - i.At > StaleSeconds);
            if (_waiting.Count == 0) return false;
            Item next = _waiting[0];
            _waiting.RemoveAt(0);
            text = next.Text;
            seconds = next.Seconds;
            _busyUntil = now + seconds;
            _busyImportant = next.Important;
            return true;
        }
    }
}
