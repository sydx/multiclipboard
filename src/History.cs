using System;
using System.Collections.Generic;

namespace MultiClipboard
{
    // Cursor is independent of insertion order. Only an external clipboard
    // change creates a new history entry.
    internal sealed class History<T> : IDisposable where T : class, IDisposable
    {
        private readonly List<T> items = new List<T>();
        public int Capacity { get; private set; }
        public int Cursor { get; private set; }
        public int Count { get { return items.Count; } }
        public T this[int index] { get { return items[index]; } }

        public History(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException("capacity");
            Capacity = capacity;
            Cursor = -1;
        }

        public void Push(T value)
        {
            if (value == null) throw new ArgumentNullException("value");
            items.Insert(0, value);
            Cursor = 0;
            Trim();
        }

        public void MarkUntracked() { Cursor = -1; }

        public int Step(int index, int delta)
        {
            if (Count == 0) return -1;
            if (delta != 1 && delta != -1) throw new ArgumentOutOfRangeException("delta");
            if (index < 0 || index >= Count) return delta == 1 ? 0 : Count - 1;
            return (index + delta + Count) % Count;
        }

        public void Select(int index)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException("index");
            Cursor = index;
        }

        public void Resize(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException("capacity");
            Capacity = capacity;
            Trim();
        }

        private void Trim()
        {
            while (items.Count > Capacity)
            {
                int i = items.Count - 1;
                items[i].Dispose();
                items.RemoveAt(i);
            }
            if (Cursor >= Count) Cursor = -1;
        }

        public void Clear()
        {
            foreach (T entry in items) entry.Dispose();
            items.Clear();
            Cursor = -1;
        }

        public void Dispose() { Clear(); }
    }
}
