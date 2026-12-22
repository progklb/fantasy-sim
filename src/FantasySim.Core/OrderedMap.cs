using System;
using System.Collections;
using System.Collections.Generic;

namespace FantasySim.Core
{
    /// <summary>
    /// A dictionary that is always walked in the order its keys were first added. An ordinary Dictionary reuses the gaps left by
    /// removed keys, so its order depends on its whole past and on the runtime. Anything a simulation walks through and also
    /// removes from belongs in one of these, or a loaded world could play out differently from the one that was saved.
    /// Keys may be removed and values changed while walking through it, but not added.
    /// </summary>
    public sealed class OrderedMap<TKey, TValue> : IReadOnlyDictionary<TKey, TValue> where TKey : notnull
    {
        private struct Entry
        {
            public TKey Key;
            public TValue Value;
            public bool Gone;
        }

        private Entry[] _entries = new Entry[4];
        private int _used, _count, _additions, _changes;

        // Only a quick way to find entries, so it is left out of saves and made again when it is behind.
        [NonSerialized] private readonly Dictionary<TKey, int> _index = new Dictionary<TKey, int>();
        [NonSerialized] private int _indexedChanges;

        private Dictionary<TKey, int> Places
        {
            get
            {
                if (_indexedChanges == _changes) return _index;
                _index.Clear();
                for (int i = 0; i < _used; i++) if (!_entries[i].Gone) _index[_entries[i].Key] = i;
                _indexedChanges = _changes;
                return _index;
            }
        }

        public int Count => _count;

        public TValue this[TKey key]
        {
            get => Places.TryGetValue(key, out int i) ? _entries[i].Value : throw new KeyNotFoundException("There is no " + key);
            set
            {
                if (Places.TryGetValue(key, out int i)) { _entries[i].Value = value; return; }
                if (_used == _entries.Length) MakeRoom();
                _index[key] = _used;
                _entries[_used++] = new Entry { Key = key, Value = value };
                _count++;
                _additions++;
                _indexedChanges = ++_changes;
            }
        }

        /// <summary>Closes the gaps left by removed keys, or grows if there are few.</summary>
        private void MakeRoom()
        {
            var next = _count * 2 > _used ? new Entry[_entries.Length * 2] : new Entry[_entries.Length];
            int to = 0;
            for (int i = 0; i < _used; i++)
            {
                if (_entries[i].Gone) continue;
                next[to] = _entries[i];
                _index[_entries[i].Key] = to++;
            }
            _entries = next;
            _used = to;
        }

        public bool ContainsKey(TKey key) => Places.ContainsKey(key);

        public bool TryGetValue(TKey key, out TValue value)
        {
            if (Places.TryGetValue(key, out int i)) { value = _entries[i].Value; return true; }
            value = default!;
            return false;
        }

        public bool Remove(TKey key)
        {
            if (!Places.TryGetValue(key, out int i)) return false;
            _index.Remove(key);
            _entries[i] = new Entry { Gone = true };
            _count--;
            _indexedChanges = ++_changes;
            return true;
        }

        public void Clear()
        {
            _index.Clear();
            _entries = new Entry[4];
            _used = _count = 0;
            _indexedChanges = ++_changes;
        }

        public Walker GetEnumerator() => new Walker(this);
        IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public ValueView Values => new ValueView(this);
        IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

        public IEnumerable<TKey> Keys
        {
            get { foreach (var kv in this) yield return kv.Key; }
        }

        public struct Walker : IEnumerator<KeyValuePair<TKey, TValue>>
        {
            private readonly OrderedMap<TKey, TValue> _map;
            private readonly int _additions;
            private int _at;

            internal Walker(OrderedMap<TKey, TValue> map) { _map = map; _additions = map._additions; _at = -1; }

            public bool MoveNext()
            {
                if (_map._additions != _additions) throw new InvalidOperationException("Something was added while walking through the map.");
                while (++_at < _map._used) if (!_map._entries[_at].Gone) return true;
                return false;
            }

            public KeyValuePair<TKey, TValue> Current => new KeyValuePair<TKey, TValue>(_map._entries[_at].Key, _map._entries[_at].Value);
            object IEnumerator.Current => Current;
            public void Reset() => _at = -1;
            public void Dispose() { }
        }

        /// <summary>The values, in order.</summary>
        public readonly struct ValueView : IEnumerable<TValue>
        {
            private readonly OrderedMap<TKey, TValue> _map;
            internal ValueView(OrderedMap<TKey, TValue> map) { _map = map; }
            public ValueWalker GetEnumerator() => new ValueWalker(_map);
            IEnumerator<TValue> IEnumerable<TValue>.GetEnumerator() => GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        public struct ValueWalker : IEnumerator<TValue>
        {
            private Walker _walker;
            internal ValueWalker(OrderedMap<TKey, TValue> map) { _walker = map.GetEnumerator(); }
            public bool MoveNext() => _walker.MoveNext();
            public TValue Current => _walker.Current.Value;
            object? IEnumerator.Current => Current;
            public void Reset() => _walker.Reset();
            public void Dispose() { }
        }
    }
}
