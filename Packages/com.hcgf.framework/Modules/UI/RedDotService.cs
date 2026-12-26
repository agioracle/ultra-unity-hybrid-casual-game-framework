using System;
using System.Collections.Generic;
using HCGF.Contracts.UI;

namespace HCGF.UI
{
    /// <summary>
    /// Hierarchical prefix-tree red-dot aggregator (e.g. "home/shop/daily" rolls up automatically
    /// into "home/shop" and "home") with leak-free subscription disposal.
    /// </summary>
    [HCGF.Contracts.Modules.Preserve]
    public sealed class RedDotService : IRedDotService
    {
        private sealed class Node
        {
            public readonly string Segment;
            public readonly string FullPath;
            public readonly Node Parent;
            public readonly Dictionary<string, Node> Children = new Dictionary<string, Node>(StringComparer.Ordinal);
            public readonly List<Action<int>> Subscribers = new List<Action<int>>(2);
            public int LeafCount;
            public int TotalCount;

            public Node(string segment, string fullPath, Node parent)
            {
                Segment = segment;
                FullPath = fullPath;
                Parent = parent;
            }
        }

        private readonly Node _root = new Node(string.Empty, string.Empty, null);

        public void SetCount(string path, int count)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            var clamped = count < 0 ? 0 : count;
            var normalized = Normalize(path);
            var node = clamped == 0 ? FindNode(normalized) : GetOrCreateNode(normalized);
            if (node == null) return;
            var delta = clamped - node.LeafCount;
            if (delta == 0) return;

            node.LeafCount = clamped;
            var cur = node;
            while (cur != null && cur != _root)
            {
                cur.TotalCount += delta;
                if (cur.Subscribers.Count > 0)
                {
                    // Snapshot iteration + exception isolation
                    var snap = cur.Subscribers.ToArray();
                    for (var i = 0; i < snap.Length; i++)
                    {
                        try { snap[i](cur.TotalCount); }
                        catch { }
                    }
                }
                cur = cur.Parent;
            }
            PruneEmptyAncestors(node);
        }

        public int GetCount(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return 0;
            var node = FindNode(Normalize(path));
            return node?.TotalCount ?? 0;
        }

        public IDisposable Subscribe(string path, Action<int> onChanged)
        {
            if (string.IsNullOrWhiteSpace(path) || onChanged == null) return EmptyDisposable.Instance;
            var node = GetOrCreateNode(Normalize(path));
            node.Subscribers.Add(onChanged);
            try { onChanged(node.TotalCount); } catch { }
            return new Sub(this, node, onChanged);
        }

        private void PruneEmptyAncestors(Node node)
        {
            var cur = node;
            while (cur != null && cur != _root)
            {
                if (cur.LeafCount != 0 || cur.TotalCount != 0 || cur.Subscribers.Count > 0 || cur.Children.Count > 0)
                    break;
                var parent = cur.Parent;
                parent?.Children.Remove(cur.Segment);
                cur = parent;
            }
        }

        private Node GetOrCreateNode(string normalized)
        {
            var segments = normalized.Split('/');
            var cur = _root;
            var built = string.Empty;
            for (var i = 0; i < segments.Length; i++)
            {
                var seg = segments[i];
                if (seg.Length == 0) continue;
                built = built.Length == 0 ? seg : built + "/" + seg;
                if (!cur.Children.TryGetValue(seg, out var next))
                {
                    next = new Node(seg, built, cur);
                    cur.Children[seg] = next;
                }
                cur = next;
            }
            return cur;
        }

        private Node FindNode(string normalized)
        {
            var segments = normalized.Split('/');
            var cur = _root;
            for (var i = 0; i < segments.Length; i++)
            {
                var seg = segments[i];
                if (seg.Length == 0) continue;
                if (!cur.Children.TryGetValue(seg, out cur)) return null;
            }
            return cur;
        }

        private static string Normalize(string path) => path.Trim().Trim('/');

        private sealed class Sub : IDisposable
        {
            private RedDotService _owner;
            private Node _node;
            private Action<int> _cb;
            public Sub(RedDotService owner, Node node, Action<int> cb) { _owner = owner; _node = node; _cb = cb; }
            public void Dispose()
            {
                if (_node != null)
                {
                    _node.Subscribers.Remove(_cb);
                    _owner?.PruneEmptyAncestors(_node);
                }
                _owner = null;
                _node = null;
                _cb = null;
            }
        }

        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new EmptyDisposable();
            public void Dispose() { }
        }
    }
}
