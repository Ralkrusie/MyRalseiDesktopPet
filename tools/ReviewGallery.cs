// Compile alongside src/*.cs with /main:ReviewGallery and run with the project root.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using RalseiPet;

internal static class ReviewGallery
{
    sealed class Cue { public double at; public string wav; }
    sealed class Card
    {
        public string action, label, form, code, description, png;
        public int chapter, w, h, cols;
        public double seconds;
        public int[] ticks;
        public List<Cue> cues;
    }

    static void Render(Card card, PetConfig config, AssetBank assets)
    {
        var playback = new ActionPlayback(config, config.actions[card.action], new Random(0), 0, actionId: card.action);
        var idleClip = config.animations[card.form + "Idle"];
        var idle = assets.Get(card.form + "Idle", idleClip.frames[0]);
        var pixels = new List<Bitmap>();
        var indices = new Dictionary<string, int>();
        var bounds = Rectangle.Empty;
        card.seconds = playback.totalSeconds;
        double start = 0;
        var random = new Random(0);
        foreach (string key in config.actions[card.action])
        {
            Clip clip = config.animations[key];
            if (clip.sound != null)
            {
                if (card.cues == null) card.cues = new List<Cue>();
                card.cues.Add(new Cue { at = start, wav = clip.sound });
            }
            start += random.Next(clip.minLoops, clip.maxLoops + 1) * clip.CycleSeconds(config.gameFramesPerSecond);
        }
        card.ticks = new int[(int)Math.Ceiling(card.seconds * 60 - 1e-8)];
        try
        {
            for (int i = 0; i < card.ticks.Length; i++)
            {
                double now = i / 60d;
                var sample = playback.Sample(now);
                int frame = config.animations[sample.clip].ImageIndex(sample.sequenceIndex);
                int mix = playback.SceneMix(config, sample, now);
                string key = AssetBank.Key(sample.clip, frame) + "/" + mix;
                int index;
                if (!indices.TryGetValue(key, out index))
                {
                    var image = assets.Get(sample.clip, frame);
                    var bitmap = mix == 16 ? new Bitmap(image) : AssetBank.BlendScene(idle, image, mix, config.animations[sample.clip].sceneBelow);
                    index = pixels.Count;
                    pixels.Add(bitmap);
                    indices.Add(key, index);
                    for (int y = 0; y < bitmap.Height; y++)
                        for (int x = 0; x < bitmap.Width; x++)
                            if (bitmap.GetPixel(x,y).A != 0)
                            {
                                var point = new Rectangle(x,y,1,1);
                                bounds = bounds.IsEmpty ? point : Rectangle.Union(bounds, point);
                            }
                }
                card.ticks[i] = index;
            }
            card.w = bounds.Width;
            card.h = bounds.Height;
            card.cols = Math.Min(12, pixels.Count);
            using (var atlas = new Bitmap(card.w * card.cols, card.h * ((pixels.Count + card.cols - 1) / card.cols)))
            using (var g = Graphics.FromImage(atlas))
            using (var bytes = new MemoryStream())
            {
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                for (int i = 0; i < pixels.Count; i++)
                    using (var crop = pixels[i].Clone(bounds, PixelFormat.Format32bppArgb))
                        g.DrawImageUnscaled(crop, (i % card.cols) * card.w, (i / card.cols) * card.h);
                atlas.Save(bytes, ImageFormat.Png);
                card.png = "data:image/png;base64," + Convert.ToBase64String(bytes.ToArray());
            }
        }
        finally { foreach (var image in pixels) image.Dispose(); }
    }

    public static void Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]);
        string file = Path.Combine(root, "Ralsei-场景审核.html");
        string html = File.ReadAllText(file);
        const string startTag = "<script id=\"data\" type=\"application/json\">";
        int start = html.IndexOf(startTag, StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("Missing scene gallery.");
        start += startTag.Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        var json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        var config = PetConfig.Load(root);
        var notes = json.Deserialize<Dictionary<string,string>>(File.ReadAllText(Path.Combine(root, "tools", "scene-notes.json")));
        var list = new List<Card>();
        const string keys = "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var chapterCodes = new Dictionary<string,string>();
        for (int chapter = 1; chapter <= 5; chapter++)
        {
            int index = 0;
            foreach (var scene in config.MenuAnimations(chapter))
                chapterCodes.Add(scene.action, ((char)('A' + chapter - 1)).ToString() + keys[index++]);
        }
        using (var assets = new AssetBank(root,config))
            foreach (var scene in config.events)
            {
                var card = new Card { action = scene.action, label = scene.label, form = scene.form,
                    chapter = PetConfig.MenuChapterFor(scene), code = chapterCodes[scene.action], description = notes.ContainsKey(scene.action) ? notes[scene.action] : "" };
                Render(card,config,assets);
                if (card.cues != null)
                    foreach (var cue in card.cues)
                        cue.wav = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(root, "assets", "sounds", cue.wav + ".wav")));
                list.Add(card);
            }
        string data = json.Serialize(list).Replace("<","\\u003c");
        string updated = html.Substring(0,start) + data + html.Substring(end);
        File.WriteAllText(file + ".tmp",updated,new UTF8Encoding(false));
        File.Replace(file + ".tmp", file, null);
        Console.WriteLine("Rendered " + list.Count + " scenes.");
    }
}
