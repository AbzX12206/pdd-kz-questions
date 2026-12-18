using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace PddTest.App.Services
{
    /// <summary>Small LRU cache of decoded thumbnails. Smaller in the low-end mode.</summary>
    public static class ImageCache
    {
        private static readonly object Gate = new object();
        private static readonly LinkedList<(string key, BitmapImage img)> Order = new LinkedList<(string, BitmapImage)>();
        private static readonly Dictionary<string, LinkedListNode<(string key, BitmapImage img)>> Map = new Dictionary<string, LinkedListNode<(string, BitmapImage)>>(StringComparer.OrdinalIgnoreCase);

        public static int Capacity { get; set; } = 300;

        public static BitmapImage? Get(string? path, int decodeWidth)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var key = path + "|" + decodeWidth;
            lock (Gate)
            {
                if (Map.TryGetValue(key, out var node))
                {
                    Order.Remove(node);
                    Order.AddFirst(node);
                    return node.Value.img;
                }
            }
            var img = WpfImageProcessor.LoadForDisplay(path!, decodeWidth);
            if (img == null) return null;
            lock (Gate)
            {
                var node = Order.AddFirst((key, img));
                Map[key] = node;
                while (Order.Count > Math.Max(10, Capacity))
                {
                    Map.Remove(Order.Last!.Value.key);
                    Order.RemoveLast();
                }
            }
            return img;
        }

        public static void Clear()
        {
            lock (Gate)
            {
                Order.Clear();
                Map.Clear();
            }
        }
    }
}
