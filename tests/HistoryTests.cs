using System;
using MultiClipboard;

internal static class HistoryTests
{
    private sealed class Item : IDisposable
    {
        public readonly string Name;
        public bool Disposed;
        public Item(string name) { Name = name; }
        public void Dispose() { Disposed = true; }
    }

    private static int checks;
    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok) throw new Exception("FAIL: " + message);
    }

    public static void Main()
    {
        Item a = new Item("A"), b = new Item("B"), c = new Item("C"), d = new Item("D");
        using (History<Item> h = new History<Item>(3))
        {
            Check(h.Count == 0 && h.Cursor == -1 && h.Step(-1, 1) == -1, "empty");
            h.Push(a);
            Check(h.Count == 1 && h.Cursor == 0 && h.Step(0, 1) == 0, "single");
            h.Push(b);
            h.Push(c);
            Check(h[0] == c && h[1] == b && h[2] == a && h.Cursor == 0, "newest first");
            h.Select(h.Step(h.Cursor, 1));
            Check(h.Cursor == 1 && h[1] == b && h[0] == c && h.Count == 3, "pointer only");
            h.Select(h.Step(h.Cursor, 1));
            Check(h.Cursor == 2 && h[2] == a, "next older");
            h.Select(h.Step(h.Cursor, 1));
            Check(h.Cursor == 0 && h.Step(0, -1) == 2, "wrap");
            h.Select(2);
            h.Push(d);
            Check(h.Cursor == 0 && h[0] == d && h[1] == c && h[2] == b, "new external copy resets pointer");
            Check(a.Disposed && !b.Disposed, "oldest item disposed");
            h.MarkUntracked();
            Check(h.Cursor == -1 && h.Step(-1, 1) == 0 && h.Step(-1, -1) == 2, "unknown current");
            h.Select(2);
            h.Resize(2);
            Check(h.Count == 2 && h.Cursor == -1 && b.Disposed, "resize drops selected old item");
            h.Resize(5);
            Check(h.Capacity == 5 && h.Count == 2, "grow");
            Item same = new Item("D");
            h.Push(same);
            Check(h.Count == 3 && h[0] == same && h[1] == d, "identical copy is a new event");
            h.Clear();
            Check(h.Count == 0 && h.Cursor == -1 && c.Disposed && d.Disposed && same.Disposed, "clear disposes all");
        }

        Item one = new Item("one"), two = new Item("two");
        using (History<Item> h = new History<Item>(1))
        {
            h.Push(one); h.Push(two);
            Check(h.Count == 1 && h[0] == two && h.Cursor == 0 && one.Disposed, "capacity one");
        }
        Check(two.Disposed, "dispose");
        Console.WriteLine("PASS: " + checks + " history checks");
    }
}
