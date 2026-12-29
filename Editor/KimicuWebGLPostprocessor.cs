using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Kimicu.Games.Editor
{
    /// <summary>Integrates only the generated Web player. No project templates or settings are edited.</summary>
    public sealed class KimicuWebGLPostprocessor : IPostprocessBuildWithReport
    {
        private const string MenuPath = "Tools/Kimicu Games/Integrate SDK in WebGL Builds";
        private const string Begin = "<!-- Kimicu Games: begin -->";
        private const string End = "<!-- Kimicu Games: end -->";
        private const string Script = "<script src=\"/kimicu.js\"></script>";
        private const string Hook = "__kimicuUnity";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        // A per-project local preference. CI may set Enabled before calling BuildPipeline.BuildPlayer.
        private static string Preference => "online.kimicu.webgl." + Application.dataPath;
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Preference, true);
            set => EditorPrefs.SetBool(Preference, value);
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            Enabled = !Enabled;
            Menu.SetChecked(MenuPath, Enabled);
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateToggle()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        public int callbackOrder => 1000;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.WebGL &&
                report.summary.result != BuildResult.Failed && report.summary.result != BuildResult.Cancelled)
                Integrate(report.summary.outputPath);
        }

        /// <summary>Returns true only if this invocation replaced the generated index.html.</summary>
        public static bool Integrate(string outputDirectory)
        {
            if (!Enabled) return false;
            try
            {
                if (string.IsNullOrWhiteSpace(outputDirectory)) throw Invalid("Missing Web build directory.");
                string root = Path.GetFullPath(outputDirectory);
                string file = Path.Combine(root, "index.html");
                if (!File.Exists(file)) throw Invalid("No index.html in " + root);
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw Invalid("index.html must be a regular file.");
                CheckFiles(root);

                // GetString keeps any UTF-8 BOM as U+FEFF. GetBytes writes it back exactly once.
                byte[] original = File.ReadAllBytes(file);
                string source = Utf8.GetString(original);
                string updated = Transform(source, out bool delayed);
                if (source == updated) return false;
                string temp = Path.Combine(root, Path.GetRandomFileName());
                bool created = false;
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        byte[] data = Utf8.GetBytes(updated);
                        stream.Write(data, 0, data.Length);
                        stream.Flush(true);
                    }
                    if (!File.ReadAllBytes(file).SequenceEqual(original))
                        throw Invalid("index.html changed during postprocessing. Rebuild the player.");
                    File.Replace(temp, file, null);
                }
                finally
                {
                    if (created && File.Exists(temp)) File.Delete(temp);
                }
                if (!delayed)
                    Debug.LogWarning("[Kimicu] Custom Web template. SDK initialization starts in <head>. " +
                        "Wait for window.__kimicuUnity.initialized before loading your engine.");
                return true;
            }
            catch (BuildFailedException) { throw; }
            catch (Exception error) { throw Invalid(error.Message); }
        }

        private static BuildFailedException Invalid(string message)
        {
            return new BuildFailedException("[Kimicu] " + message +
                " For builds targeting other platforms, disable " + MenuPath + ".");
        }

        // Match the portal's reserved filenames. Never follow links outside a build.
        private static void CheckFiles(string folder)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                if ((attributes & FileAttributes.Directory) != 0) CheckFiles(path);
                else if (Regex.IsMatch(Path.GetFileName(path),
                    @"^(?:playgama-bridge-config\.json|kimicu-playgama\.js|playgama[-.](?:bridge|loader)(?:[-.]loader)?(?:\.min)?\.js)$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw Invalid("Remove the separate Playgama file " + path + " from the original build.");
            }
        }

        // Kimicu.init() memoizes the request and resets it after failure. The later C# InitAsync()
        // still needs to call it so the .jslib can bind its callbacks. Build And Run has no adapter.
        private const string Bootstrap = @"<script>
window.__kimicuUnity = (function () {
  var Kimicu = window.Kimicu, active = false, previous = -1;
  function failed(error) {
    active = false;
    console.warn('[Kimicu] SDK unavailable during Unity loading.', error);
  }
  var initialized = Promise.resolve();
  if (Kimicu && typeof Kimicu.init === 'function') {
    initialized = initialized.then(function () { return Kimicu.init(); })
      .then(function () { active = true; }, failed);
  }
  return {
    initialized: initialized,
    load: function (element) {
      initialized.then(function () { document.body.appendChild(element); });
    },
    progress: function (fraction) {
      if (!active || typeof Kimicu.progress !== 'function' || !Number.isFinite(fraction)) return;
      var percent = Math.min(100, Math.max(0, Math.floor(fraction * 100)));
      if (percent <= previous) return;
      previous = percent;
      Promise.resolve().then(function () { return Kimicu.progress(percent); }).catch(failed);
    }
  };
})();
</script>";

        // Read actual tags, not apparent markup in comments, quoted attributes, or inline script text.
        private static readonly Regex Token = new Regex(
            @"<!--.*?-->|<(?<name>/?[a-z][\w:.-]*)(?<attrs>(?:[^<>'""]|'[^']*'|""[^""]*"")*)>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        private static readonly Regex Attribute = new Regex(
            @"(?<key>[^\s'""=<>/]+)(?:\s*=\s*(?:""(?<val>[^""]*)""|'(?<val>[^']*)'|(?<val>[^\s>]+)))?",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        private static readonly Regex Foreign = new Regex(
            @"playgama[-.](?:bridge|loader)|bridge\.playgama\.com|kimicu-playgama|@playgama/bridge|\bbridge\s*\.\s*initialize\s*\(",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex HeadTrivia = new Regex(
            @"\A\uFEFF?(?:[ \r\n\t\f]|(?><!--.*?-->)|<!doctype\s+html[^>]*>)*\z",
            RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

        private sealed class Tag
        {
            public int Start, Content, After;
            public string Name, Text = "";
            public readonly Dictionary<string,string> Attrs = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            public string Get(string key) => Attrs.TryGetValue(key, out string value) ? value.Trim() : "";
        }

        private static IEnumerable<Tag> ReadTags(string html)
        {
            int offset = 0;
            while (true)
            {
                Match match = Token.Match(html, offset);
                if (!match.Success) yield break;
                offset = match.Index + match.Length;
                if (!match.Groups["name"].Success) continue;
                var tag = new Tag
                {
                    Name = match.Groups["name"].Value.ToLowerInvariant(),
                    Start = match.Index, Content = offset, After = offset
                };
                if (tag.Name == "script" || tag.Name == "base")
                {
                    foreach (Match attr in Attribute.Matches(match.Groups["attrs"].Value))
                    {
                        string key = attr.Groups["key"].Value;
                        if (tag.Attrs.ContainsKey(key)) throw Invalid("Duplicate " + key + " attribute.");
                        tag.Attrs[key] = WebUtility.HtmlDecode(attr.Groups["val"].Value);
                    }
                }
                switch (tag.Name)
                {
                    case "script": case "style": case "title": case "textarea": case "noscript": case "template":
                        Match close = new Regex(@"</" + tag.Name + @"\s*>",
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Match(html, offset);
                        if (!close.Success) throw Invalid("Unclosed <" + tag.Name + "> in index.html.");
                        if (tag.Name == "script") tag.Text = html.Substring(offset, close.Index - offset);
                        tag.After = offset = close.Index + close.Length;
                        break;
                }
                yield return tag;
            }
        }

        internal static string Transform(string html, out bool delayed)
        {
            delayed = false;
            if (html.IndexOf('\0') >= 0) throw Invalid("Save index.html as UTF-8.");
            List<Tag> tags = ReadTags(html).ToList();
            var scripts = tags.Where(t => t.Name == "script").ToList();
            if (scripts.Any(t => Foreign.IsMatch(t.Get("src")) || Foreign.IsMatch(t.Text)))
                throw Invalid("Remove the separate Playgama Bridge integration. Export adds it automatically.");
            if (tags.Any(t => t.Name == "base" && !new[] {"", ".", "./"}.Contains(t.Get("href"))))
                throw Invalid("Remove the custom <base href> or use ./ for portable builds.");

            var head = tags.FirstOrDefault(t => t.Name == "head");
            var body = tags.FirstOrDefault(t => t.Name == "body");
            var close = tags.FirstOrDefault(t => t.Name == "/head");
            if (head == null && body != null && close == null && tags.TakeWhile(t => t != body).All(t => t.Name == "html"))
            {
                html = html.Insert(body.Start, "<head></head>");
                return Transform(html, out delayed);
            }
            if (head == null || close == null || head.After > close.Start ||
                tags.Count(t => t.Name == "head" || t.Name == "/head") != 2 ||
                (body != null && body.Start < close.After) || scripts.Any(t => t.Start < head.Start))
                throw Invalid("Use a single explicit <head> before the body of index.html.");

            // Text or a non-metadata tag implicitly closes the HTML head in a browser.
            int insert = scripts.Count != 0 && scripts[0].Start < close.Start ? scripts[0].Start : close.Start;
            int offset = 0;
            foreach (Tag tag in tags)
            {
                if (!HeadTrivia.IsMatch(html.Substring(offset, tag.Start - offset)))
                    throw Invalid("Unexpected text before the SDK in <head>.");
                if (tag.Start == insert) break;
                if (tag.Start < head.Start ? tag.Name != "html" : tag != head &&
                    !new[] {"meta", "title", "style", "link", "base", "noscript", "template"}.Contains(tag.Name))
                    throw Invalid("Unexpected <" + tag.Name + "> before the SDK in <head>.");
                offset = tag.After;
            }

            var known = scripts.Where(t => Regex.IsMatch(t.Get("src"), @"(^|/)kimicu\.js([?#]|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToList();
            Tag sdk = known.FirstOrDefault();
            if (known.Count > 1 || (sdk != null && (sdk != scripts[0] || sdk.Start >= close.Start ||
                sdk.Get("src") != "/kimicu.js" || sdk.Attrs.ContainsKey("async") ||
                sdk.Attrs.ContainsKey("defer") || sdk.Attrs.ContainsKey("nomodule") ||
                !new[] {"", "text/javascript", "application/javascript"}.Contains(sdk.Get("type").ToLowerInvariant()))))
                throw Invalid("Use exactly one synchronous <script src=\"/kimicu.js\"></script> first in <head>.");

            string nl = html.Contains("\r\n") ? "\r\n" : "\n";
            string bootstrap = Bootstrap.Replace("\r\n", "\n").Replace("\n", nl);
            string sdkTag = sdk == null ? Script : html.Substring(sdk.Start, sdk.After - sdk.Start);
            string block = string.Join(nl, Begin, sdkTag, bootstrap, End);
            if (html.Contains(Begin) || html.Contains(End))
            {
                int blockStart = html.IndexOf(block, StringComparison.Ordinal);
                if (sdk == null || blockStart < 0 || blockStart != sdk.Start - Begin.Length - nl.Length ||
                    html.IndexOf(Begin, StringComparison.Ordinal) != html.LastIndexOf(Begin, StringComparison.Ordinal) ||
                    html.IndexOf(End, StringComparison.Ordinal) != html.LastIndexOf(End, StringComparison.Ordinal))
                    throw Invalid("The generated SDK block was modified. Use a clean Web build.");
                return html;
            }
            if (html.Contains(Hook)) throw Invalid("A custom script already uses the reserved " + Hook + " name.");

            string result = DelayUnityLoader(html, scripts, close.After, nl, out delayed);
            if (sdk != null) return result.Remove(sdk.Start, sdk.After - sdk.Start).Insert(sdk.Start, block);

            // Keep charset declarations near the beginning of the file, ahead of the generated block.
            return result.Insert(insert, block + nl);
        }

        private static readonly Regex Dynamic = new Regex(
            @"(?m)^[ \t]*var\s+script\s*=\s*document\.createElement\(['""]script['""]\);\s*" +
            @"script\.src\s*=\s*loaderUrl;\s*script\.onload\s*=\s*\(\)\s*=>\s*\{\s*" +
            @"createUnityInstance\(\s*canvas,\s*config,\s*\(progress\)\s*=>\s*\{");
        private static readonly Regex Append = new Regex(@"(?m)^[ \t]*(?<call>document\.body\.appendChild\(script\);)[ \t]*\r?$");

        private static string DelayUnityLoader(string html, List<Tag> scripts, int start, string nl, out bool delayed)
        {
            delayed = false;
            var launches = scripts.Where(t => t.Start >= start && t.Text.Contains("createUnityInstance(")).ToList();
            if (launches.Count != 1) return html;
            var entry = launches[0];
            const string launch = "createUnityInstance(";
            if (entry.Attrs.Count != 0 || entry.Text.IndexOf(launch, StringComparison.Ordinal) !=
                entry.Text.LastIndexOf(launch, StringComparison.Ordinal)) return html;

            // Unity 6 Default and PWA. Keep Unity's own loader, callback and progress display intact.
            Match loaderStart = Dynamic.Match(entry.Text);
            MatchCollection appends = Append.Matches(entry.Text);
            if (loaderStart.Success && appends.Count == 1 && appends[0].Index > loaderStart.Index + loaderStart.Length)
            {
                Group call = appends[0].Groups["call"];
                delayed = true;
                return html.Remove(entry.Content + call.Index, call.Length)
                    .Insert(entry.Content + call.Index, "window.__kimicuUnity.load(script);")
                    .Insert(entry.Content + loaderStart.Index + loaderStart.Length, nl + "          window.__kimicuUnity.progress(progress);");
            }

            // Unity 6 Minimal uses a static loader followed by one inline startup script.
            int index = scripts.IndexOf(entry);
            if (index < 1) return html;
            Tag loader = scripts[index - 1];
            if (loader.Start < start || loader.Attrs.Count != 1 ||
                !Regex.IsMatch(loader.Get("src"), @"^(?:\./)?Build/[^/]+\.loader\.js$") ||
                loader.Text.Trim().Length != 0 || html.Substring(loader.After, entry.Start - loader.After).Trim().Length != 0 ||
                !entry.Text.Contains("createUnityInstance(document.querySelector(\"#unity-canvas\"), {")) return html;

            const string tail = "}).then((unityInstance) => {";
            int finish = entry.Text.IndexOf(tail, StringComparison.Ordinal);
            if (finish < 0 || finish != entry.Text.LastIndexOf(tail, StringComparison.Ordinal)) return html;
            string code = entry.Text.Insert(finish + 1, ", window.__kimicuUnity.progress");
            string replacement = "<script data-loader=\"" + WebUtility.HtmlEncode(loader.Get("src")) + "\">" + nl +
                "(function () {" + nl +
                "  var loader = document.createElement('script');" + nl +
                "  loader.src = document.currentScript.getAttribute('data-loader');" + nl +
                "  loader.onload = function () {" + code + nl + "  };" + nl +
                "  loader.onerror = function () { console.error('[Kimicu] Unity loader unavailable.', loader.src); };" + nl +
                "  window.__kimicuUnity.load(loader);" + nl +
                "})();" + nl + "</script>";
            delayed = true;
            return html.Remove(loader.Start, entry.After - loader.Start).Insert(loader.Start, replacement);
        }
    }
}
