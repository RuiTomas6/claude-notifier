// PopAI - minimal "island" notifier for Claude Code, Codex and Antigravity (Windows).
// Hosted by PopAI.ps1 (compiled with the .NET Framework csc, loaded in memory).
// Claude Code talks to it through official HTTP hooks on 127.0.0.1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PopAI
{
    // ================================================================ config
    public class Config
    {
        public int Port { get; set; }
        public string Token { get; set; }
        public string Theme { get; set; }            // auto | dark | light
        public int Width { get; set; }
        public int TopOffset { get; set; }
        public int DoneCollapseSec { get; set; }
        public int ErrorCollapseSec { get; set; }
        public int PermissionTimeoutSec { get; set; }
        public bool Sounds { get; set; }
        public bool NotifyDone { get; set; }
        public bool NotifyInput { get; set; }
        public bool NotifyPermission { get; set; }
        public bool NotifyError { get; set; }
        public bool StartWithWindows { get; set; }
        public bool Pinned { get; set; }
        public bool TrayIcon { get; set; }
        public bool Glass { get; set; }             // frosted glass (blur of what is behind)
        public int GlassTint { get; set; }          // 0-100, opacity of the white tint over the blur
        public bool HideFromCapture { get; set; }   // needed so the blur does not capture the card itself
        public int SoundVolume { get; set; }        // 0-100
        public bool ShowIsland { get; set; }
        public bool QuietFullscreen { get; set; }   // hide while a full-screen app / game / presentation is in front
        public string Language { get; set; }        // auto | pt | en
        public string Logo { get; set; }            // island (own mark) | spark
        public bool AgentClaude { get; set; }       // integrate with Claude Code
        public bool AgentAntigravity { get; set; }  // integrate with Google Antigravity
        public bool AgentCodex { get; set; }        // integrate with OpenAI Codex
        public bool AntigravityApproveCommands { get; set; }  // every Antigravity terminal command waits for Allow/Deny on the card
        public bool ShowSettingsOnStart { get; set; }
        public bool AutoSend { get; set; }          // reply buttons send (Enter) when the right conversation is open
        public int OffX { get; set; }               // where the ball was dragged to (px from top-centre)
        public int OffY { get; set; }

        public Config()
        {
            Port = 47321; Token = ""; Theme = "dark"; Width = 330; TopOffset = 8;
            DoneCollapseSec = 8; ErrorCollapseSec = 20; PermissionTimeoutSec = 45;
            Sounds = true; NotifyDone = true; NotifyInput = true; NotifyPermission = true; NotifyError = true;
            StartWithWindows = true; Pinned = false; TrayIcon = true;
            Glass = true; GlassTint = 66; HideFromCapture = true; SoundVolume = 18; ShowIsland = true;
            QuietFullscreen = true; Language = "auto"; AutoSend = true; Logo = "island";
            AgentClaude = true; AgentAntigravity = false; AgentCodex = false; AntigravityApproveCommands = false; ShowSettingsOnStart = false;
        }

        public static readonly string Dir = Path.Combine(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"), "notifier");
        public static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        public static Config Load()
        {
            Config c = null;
            try { if (File.Exists(FilePath)) c = U.Js().Deserialize<Config>(File.ReadAllText(FilePath, Encoding.UTF8)); }
            catch { }
            bool save = c == null;
            if (c == null) c = new Config();
            else
            {
                // add options introduced by newer versions to the file
                string txt = "";
                try { txt = File.ReadAllText(FilePath, Encoding.UTF8); } catch { }
                foreach (var p in typeof(Config).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    if (txt.IndexOf("\"" + p.Name + "\"", StringComparison.Ordinal) < 0) save = true;
            }
            if (string.IsNullOrEmpty(c.Token)) { c.Token = U.NewToken(); save = true; }
            if (save) c.Save();
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var d = new Dictionary<string, object>();
                foreach (var p in typeof(Config).GetProperties(BindingFlags.Public | BindingFlags.Instance)) d[p.Name] = p.GetValue(this, null);
                File.WriteAllText(FilePath, U.Pretty(d), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // ================================================================ utils
    static class U
    {
        static readonly Stopwatch sw = Stopwatch.StartNew();
        public static long Ms() { return sw.ElapsedMilliseconds; }
        public static long Wall() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        public static JavaScriptSerializer Js()
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            js.RecursionLimit = 256;
            return js;
        }

        public static string NewToken()
        {
            var b = new byte[16];
            using (var r = System.Security.Cryptography.RandomNumberGenerator.Create()) r.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        public static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return "";
            return v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v)) return null;
            return v as Dictionary<string, object>;
        }

        public static string Clean(string t)
        {
            if (string.IsNullOrEmpty(t)) return "";
            t = Regex.Replace(t, "```[\\s\\S]*?```", " ");
            t = Regex.Replace(t, "\\[([^\\]]+)\\]\\([^)]*\\)", "$1");
            t = Regex.Replace(t, "[*`_]{1,3}", "");
            t = Regex.Replace(t, "(?m)^\\s*(#+|[-*>]|\\d+\\.)\\s+", "");
            t = t.Replace("\r", "");
            t = Regex.Replace(t, "\\n{3,}", "\n\n");
            return t.Trim();
        }

        public static string Trunc(string s, int n) { return s == null ? "" : (s.Length <= n ? s : s.Substring(0, n) + "…"); }

        public static string Ago(long wallTs)
        {
            long sec = Math.Max(0, (Wall() - wallTs) / 1000);
            if (sec < 45) return L.T("agora", "now");
            if (sec < 3600) return (sec / 60) + L.T(" min", " min");
            return (sec / 3600) + " h";
        }

        // ---- pretty JSON writer (settings.json / config / error details)
        public static string Pretty(object o) { var sb = new StringBuilder(); W(o, sb, 0); sb.Append('\n'); return sb.ToString(); }

        static void W(object o, StringBuilder sb, int ind)
        {
            if (o == null) { sb.Append("null"); return; }
            if (o is string) { Q((string)o, sb); return; }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            var dict = o as IDictionary;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n"); int i = 0;
                foreach (DictionaryEntry e in dict)
                {
                    sb.Append(' ', ind + 2); Q(Convert.ToString(e.Key), sb); sb.Append(": ");
                    W(e.Value, sb, ind + 2);
                    if (++i < dict.Count) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', ind).Append('}'); return;
            }
            var list = o as IEnumerable;
            if (list != null)
            {
                var items = new List<object>(); foreach (var x in list) items.Add(x);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(' ', ind + 2); W(items[i], sb, ind + 2);
                    if (i < items.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', ind).Append(']'); return;
            }
            if (o is IFormattable) { sb.Append(((IFormattable)o).ToString(null, CultureInfo.InvariantCulture)); return; }
            Q(o.ToString(), sb);
        }

        static void Q(string s, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static void Log(string msg)
        {
            try { File.AppendAllText(Path.Combine(Config.Dir, "notifier.log"), DateTime.Now.ToString("s") + "  " + msg + "\r\n"); }
            catch { }
        }
    }

    // ================================================================ language
    static class L
    {
        public static bool En;
        public static void Set(string lang)
        {
            if (lang == "en") En = true;
            else if (lang == "pt") En = false;
            else En = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pt";
        }
        public static string T(string pt, string en) { return En ? en : pt; }
    }

    // ================================================================ model
    class Sess
    {
        public string Id = "", Project = "", State = "idle", Message = "", Detail = "", Ask = "", ErrorDetails = "";
        public List<string> Actions = new List<string>();
        public long Ts;
        public bool Dismissed;
        public string Title = "", TranscriptPath = "";   // conversation title (as the Claude window shows it)
        public string Agent = "claude";                  // claude | antigravity
        public string PendingCmd = ""; public long PendingSince;   // Antigravity: command that has not finished yet
        public long WorkStart;                            // when the current task was given
        public int Order;                                 // stable order for switching between sessions
        public List<string> StepNames = new List<string>(), StepStatus = new List<string>();
    }

    class PermReq
    {
        public string SessionId = "", Project = "", Tool = "", Description = "", Summary = "", Agent = "claude";
        public long WallTs, Started, Deadline;
        public readonly ManualResetEvent Ev = new ManualResetEvent(false);
        public volatile string Result;  // allow | deny | pass
    }

    class Btn { public string Label, Action; public bool Primary; public RectangleF R; }

    class View
    {
        public string State = "idle", Project = "", Title = "", Body = "", Code = "", Ask = "", Time = "";
        public int Others, Index, Count;
        public string SessionId = "", ProgressText = "", Agent = "claude";
        public float Progress = -1;
        public bool Closable, CanDetails, CanReply, Replying;
        public List<Btn> Buttons = new List<Btn>();
        public PermReq Perm;
        // layout (device px, relative to the card's top-left)
        public float H, TitleCY;
        public RectangleF BodyR, CodeR, AskR, CloseR, ChevR, PenR, PrevR, NextR, ProgR, InputR;
        public string Signature()
        {
            var sb = new StringBuilder(State).Append('|').Append(Title).Append('|').Append(Body).Append('|')
                .Append(Code).Append('|').Append(Ask).Append('|').Append(Project).Append('|').Append(Others)
                .Append('|').Append(Agent).Append('|').Append(Index).Append('/').Append(Count).Append('|').Append(ProgressText).Append('|').Append(Replying);
            foreach (var b in Buttons) sb.Append('|').Append(b.Label);
            return sb.ToString();
        }
    }

    // ================================================================ transcript
    static class Transcript
    {
        // Title of the conversation, as the Claude desktop app shows it in its window title.
        public static string Title(string path)
        {
            string title = "", summary = "";
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                var js = U.Js();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        if (line.Length > 4000) continue;
                        bool ct = line.IndexOf("\"custom-title\"", StringComparison.Ordinal) >= 0;
                        bool sm = !ct && line.IndexOf("\"type\":\"summary\"", StringComparison.Ordinal) >= 0;
                        if (!ct && !sm) continue;
                        try
                        {
                            var e = js.Deserialize<Dictionary<string, object>>(line);
                            if (ct) { string t = U.Str(e, "customTitle"); if (t.Length > 0) title = t; }
                            else { string t = U.Str(e, "summary"); if (t.Length > 0) summary = t; }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { U.Log("title: " + ex.Message); }
            return title.Length > 0 ? title : summary;
        }

        // Last assistant text of the current turn and, in the Claude desktop app,
        // the wrap_up card (recap / ask / reply buttons).
        public static void Fill(Sess s, string path, string lastMsg)
        {
            string text = "";
            s.Message = ""; s.Ask = ""; s.Actions.Clear();
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string tail;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        long start = Math.Max(0, fs.Length - 3 * 1024 * 1024);
                        fs.Seek(start, SeekOrigin.Begin);
                        tail = new StreamReader(fs, Encoding.UTF8).ReadToEnd();
                        if (start > 0) { int nl = tail.IndexOf('\n'); tail = nl >= 0 ? tail.Substring(nl + 1) : ""; }
                    }
                    var js = U.Js();
                    string[] lines = tail.Split('\n');
                    bool wrap = false;
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0) continue;
                        Dictionary<string, object> e;
                        try { e = js.Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                        var msg = U.Obj(e, "message");
                        if (msg == null) continue;
                        object co; msg.TryGetValue("content", out co);
                        string type = U.Str(e, "type");
                        if (type == "user")
                        {
                            if (co is string) break;   // real prompt = start of this turn
                            var arr = co as ArrayList;
                            bool toolResult = false;
                            if (arr != null) foreach (var it in arr) { var di = it as Dictionary<string, object>; if (di != null && U.Str(di, "type") == "tool_result") toolResult = true; }
                            if (!toolResult) break;
                            continue;
                        }
                        if (type != "assistant") continue;
                        var items = co as ArrayList;
                        if (items == null) continue;
                        for (int j = items.Count - 1; j >= 0; j--)
                        {
                            var it = items[j] as Dictionary<string, object>;
                            if (it == null) continue;
                            string itype = U.Str(it, "type");
                            if (itype == "text" && text.Length == 0) text = U.Str(it, "text");
                            if (itype == "tool_use" && !wrap && U.Str(it, "name").EndsWith("wrap_up"))
                            {
                                wrap = true;
                                var inp = U.Obj(it, "input");
                                s.Message = U.Clean(U.Str(inp, "recap"));
                                s.Ask = U.Clean(U.Str(inp, "ask"));
                                object ao = null;
                                if (inp != null) inp.TryGetValue("actions", out ao);
                                if (ao is string) { try { ao = js.DeserializeObject((string)ao); } catch { ao = null; } }
                                var acts = ao as IEnumerable;
                                if (acts != null && !(ao is string))
                                    foreach (var a in acts)
                                    {
                                        var ad = a as Dictionary<string, object>;
                                        if (ad == null) continue;
                                        string lbl = U.Str(ad, "label");
                                        if (lbl.Length == 0) lbl = U.Str(ad, "action");
                                        if (lbl.Length > 0 && s.Actions.Count < 3) s.Actions.Add(lbl);
                                    }
                            }
                        }
                        if (text.Length > 0 && wrap) break;
                    }
                }
            }
            catch (Exception ex) { U.Log("transcript: " + ex.Message); }

            if (text.Length == 0) text = lastMsg ?? "";
            FromText(s, text);
        }

        public static void FillFromText(Sess s, string text) { s.Message = ""; s.Ask = ""; s.Actions.Clear(); FromText(s, text); }

        static void FromText(Sess s, string text)
        {
            text = U.Clean(text ?? "");
            if (s.Message.Length == 0)
            {
                var parts = text.Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
                s.Message = parts.Length > 0 ? parts[parts.Length - 1].Trim() : "";
            }
            if (s.Ask.Length == 0)
            {
                string t = text.Length > 700 ? text.Substring(text.Length - 700) : text;
                var m = Regex.Matches(t, "[^.!?\\n]*\\?");
                if (m.Count > 0) s.Ask = m[m.Count - 1].Value.Trim();
                if (s.Ask.Length > 0 && s.Message.EndsWith(s.Ask)) s.Message = s.Message.Substring(0, s.Message.Length - s.Ask.Length).Trim();
            }
            if (s.Message.Length == 0 && s.Ask.Length == 0) s.Message = L.T("Pronto.", "Done.");
        }
    }

    // ================================================================ agents
    static class Agents
    {
        public static string Name(string a) { return a == "antigravity" ? "Antigravity" : a == "codex" ? "Codex" : "Claude"; }
        public static string Process(string a) { return a == "antigravity" ? "Antigravity" : a == "codex" ? "Codex" : "claude"; }
    }

    static class Codex
    {
        public static bool Installed()
        {
            if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Codex"))) return true;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    if (dir.Trim().Length == 0) continue;
                    foreach (var n in new[] { "codex.cmd", "codex.exe" })
                        if (File.Exists(Path.Combine(dir.Trim(), n))) return true;
                }
                catch { }
            }
            return false;
        }
    }

    // ================================================================ Antigravity
    static class Antigravity
    {
        // Last model answer of the current turn, from Antigravity's transcript.jsonl
        public static void Fill(Sess s, string path)
        {
            string text = "";
            s.Message = ""; s.Ask = ""; s.Actions.Clear();
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string tail;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        long start = Math.Max(0, fs.Length - 2 * 1024 * 1024);
                        fs.Seek(start, SeekOrigin.Begin);
                        tail = new StreamReader(fs, Encoding.UTF8).ReadToEnd();
                        if (start > 0) { int nl = tail.IndexOf('\n'); tail = nl >= 0 ? tail.Substring(nl + 1) : ""; }
                    }
                    var js = U.Js();
                    var lines = tail.Split('\n');
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0) continue;
                        Dictionary<string, object> e;
                        try { e = js.Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                        if (U.Str(e, "type") == "USER_INPUT") break;
                        if (U.Str(e, "source") == "MODEL" && U.Str(e, "type") == "PLANNER_RESPONSE")
                        {
                            string c = U.Str(e, "content");
                            if (c.Trim().Length > 0) { text = c; break; }
                        }
                    }
                }
            }
            catch (Exception ex) { U.Log("ag transcript: " + ex.Message); }
            Transcript.FillFromText(s, text);
        }

        static string CleanInput(string t)
        {
            var m = Regex.Match(t ?? "", "<USER_REQUEST>([\\s\\S]*?)</USER_REQUEST>");
            if (m.Success) t = m.Groups[1].Value;
            return U.Trunc(U.Clean(t ?? "").Trim(), 400);
        }

        // Antigravity hook payload -> the notifier's own events (same shapes as Claude Code's)
        public static Dictionary<string, object> Translate(string agEvt, Dictionary<string, object> a, Config cfg, out string evt)
        {
            evt = null;
            var d = new Dictionary<string, object>();
            d["session_id"] = "ag:" + U.Str(a, "conversationId");
            d["agent"] = "antigravity";
            string cwd = U.Str(a, "cwd");
            if (cwd.Length == 0)
            {
                object wp; a.TryGetValue("workspacePaths", out wp);
                var arr = wp as ArrayList;
                if (arr != null && arr.Count > 0 && arr[0] != null) cwd = arr[0].ToString();
            }
            if (cwd.StartsWith("file:///")) cwd = Uri.UnescapeDataString(cwd.Substring(8));
            d["cwd"] = cwd;
            d["transcript_path"] = U.Str(a, "transcriptPath");
            var tc = U.Obj(a, "toolCall");
            if (tc != null)
            {
                d["tool_name"] = U.Str(tc, "name");
                d["tool_input"] = U.Obj(tc, "args") ?? new Dictionary<string, object>();
                d["tool_use_id"] = U.Str(tc, "id");
            }
            switch (agEvt)
            {
                case "ag-start": evt = "start"; break;
                case "ag-preinv":
                {
                    object n; a.TryGetValue("invocationNum", out n);
                    int num = 1; try { num = Convert.ToInt32(n); } catch { }
                    if (num == 0) { evt = "prompt"; d["prompt"] = CleanInput(U.Str(a, "lastUserInput")); }
                    break;
                }
                case "ag-pre":
                {
                    string name = U.Str(d, "tool_name");
                    if (name == "ask_question") { evt = "ask"; d["tool_name"] = "ask_question"; }
                    else if (name == "run_command" && cfg.AntigravityApproveCommands) evt = "permission";
                    else evt = "pre";
                    break;
                }
                case "ag-post":
                    evt = "tool";
                    if (U.Str(a, "error").Length > 0) d["hook_event_name"] = "PostToolUseFailure";
                    break;
                case "ag-stop":
                {
                    string reason = U.Str(a, "terminationReason"), err = U.Str(a, "error");
                    if (reason == "ERROR" || reason.StartsWith("MAX_")) { evt = "stopfail"; d["error"] = err.Length > 0 ? err : reason; }
                    else if (reason == "USER_CANCELED") { evt = "stop"; d["cancelled"] = true; }
                    else evt = "stop";
                    break;
                }
            }
            return d;
        }

        public static bool Installed()
        {
            return Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Antigravity"))
                || Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".gemini\antigravity"));
        }
    }

    // ================================================================ HTTP server (hooks)
    class Server
    {
        readonly Island ui;
        TcpListener listener;
        readonly Dictionary<string, long> seen = new Dictionary<string, long>();

        public Server(Island ui) { this.ui = ui; }

        public bool Start(int port)
        {
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
            }
            catch (Exception ex) { U.Log("listen: " + ex.Message); return false; }
            var t = new Thread(Loop); t.IsBackground = true; t.Start();
            return true;
        }

        void Loop()
        {
            while (true)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); } catch { return; }
                ThreadPool.QueueUserWorkItem(Handle, c);
            }
        }

        void Handle(object o)
        {
            var c = (TcpClient)o;
            try
            {
                using (c)
                {
                    var ns = c.GetStream();
                    ns.ReadTimeout = 10000;
                    string target; byte[] body;
                    if (!ReadRequest(ns, out target, out body)) return;
                    string resp = Dispatch(c, target, Encoding.UTF8.GetString(body));
                    byte[] rb = Encoding.UTF8.GetBytes(resp ?? "{}");
                    string head = (resp == null ? "HTTP/1.1 403 Forbidden\r\n" : "HTTP/1.1 200 OK\r\n") +
                                  "Content-Type: application/json\r\nContent-Length: " + rb.Length + "\r\nConnection: close\r\n\r\n";
                    byte[] hb = Encoding.ASCII.GetBytes(head);
                    ns.Write(hb, 0, hb.Length);
                    ns.Write(rb, 0, rb.Length);
                }
            }
            catch (Exception ex) { U.Log("http: " + ex.Message); }
        }

        static bool ReadRequest(NetworkStream ns, out string target, out byte[] body)
        {
            target = ""; body = new byte[0];
            var buf = new MemoryStream();
            var one = new byte[4096];
            int headerEnd = -1;
            while (headerEnd < 0)
            {
                int n = ns.Read(one, 0, one.Length);
                if (n <= 0) return false;
                buf.Write(one, 0, n);
                byte[] all = buf.GetBuffer();
                for (int i = 3; i < buf.Length; i++)
                    if (all[i - 3] == 13 && all[i - 2] == 10 && all[i - 1] == 13 && all[i] == 10) { headerEnd = i + 1; break; }
                if (buf.Length > 1 << 20) return false;
            }
            byte[] data = buf.ToArray();
            string head = Encoding.ASCII.GetString(data, 0, headerEnd);
            string[] lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] rl = lines[0].Split(' ');
            if (rl.Length < 2) return false;
            target = rl[1];
            int len = 0;
            foreach (var l in lines)
                if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l.Substring(15).Trim(), out len);
            if (len > 64 << 20) return false;
            body = new byte[len];
            int have = Math.Min(len, data.Length - headerEnd);
            Array.Copy(data, headerEnd, body, 0, have);
            while (have < len)
            {
                int n = ns.Read(body, have, len - have);
                if (n <= 0) return false;
                have += n;
            }
            return true;
        }

        bool Duplicate(string key)
        {
            long now = U.Ms();
            lock (seen)
            {
                if (seen.Count > 500)
                {
                    var old = new List<string>();
                    foreach (var kv in seen) if (now - kv.Value > 10000) old.Add(kv.Key);
                    foreach (var k in old) seen.Remove(k);
                }
                long t;
                if (seen.TryGetValue(key, out t) && now - t < 4000) return true;
                seen[key] = now;
                return false;
            }
        }

        string Dispatch(TcpClient c, string target, string json)
        {
            string path = target, query = "";
            int q = target.IndexOf('?');
            if (q >= 0) { path = target.Substring(0, q); query = target.Substring(q + 1); }
            string token = "";
            foreach (var part in query.Split('&'))
                if (part.StartsWith("k=")) token = Uri.UnescapeDataString(part.Substring(2));
            if (token != ui.Cfg.Token) return null;
            if (path == "/ui/show") { ui.Post(delegate { ui.ShowFromLauncher(); }); return "{}"; }
            if (path == "/ui/settings") { ui.Post(delegate { ui.OpenSettings(); }); return "{}"; }
            if (path == "/debug/settingsshot") { ui.Post(delegate { ui.SettingsShot(Path.Combine(Config.Dir, "settings.png")); }); return "{}"; }
            if (path == "/debug/act")   // test helper: same as clicking a button of the card
            {
                Dictionary<string, object> dd = null;
                try { dd = U.Js().Deserialize<Dictionary<string, object>>(json); } catch { }
                string act = U.Str(dd, "action");
                if (act.Length > 0) ui.Post(delegate { ui.DebugAct(act); });
                return "{}";
            }
            if (path == "/debug/snapshot")
            {
                string f = Path.Combine(Config.Dir, "snapshot.png");
                bool plain = query.Contains("plain=1"), clear = query.Contains("transparent=1");
                try { ui.Invoke((MethodInvoker)delegate { ui.SaveSnapshot(f, plain, clear); }); } catch (Exception ex) { U.Log("snap: " + ex.Message); }
                return "{}";
            }
            if (!path.StartsWith("/hook/")) return "{}";
            string evt = path.Substring(6);

            Dictionary<string, object> d;
            try { d = U.Js().Deserialize<Dictionary<string, object>>(json); } catch { d = null; }
            if (d == null) d = new Dictionary<string, object>();

            bool ag = evt.StartsWith("ag-");
            if (ag)
            {
                if (!ui.Cfg.AgentAntigravity) return "{}";
                string mapped;
                d = Antigravity.Translate(evt, d, ui.Cfg, out mapped);
                if (mapped == null) return "{}";
                evt = mapped;
            }
            else if (evt.StartsWith("cx-"))
            {
                // Codex hooks use the same payload names as Claude Code's
                if (!ui.Cfg.AgentCodex) return "{}";
                evt = evt.Substring(3);
                d["agent"] = "codex";
                string csid = U.Str(d, "session_id");
                d["session_id"] = "cx:" + csid;
            }
            else if (!ui.Cfg.AgentClaude) return "{}";

            string sid = U.Str(d, "session_id");
            string uid = U.Str(d, "tool_use_id");
            if (Duplicate(evt + "|" + sid + "|" + (uid.Length > 0 ? uid : json.GetHashCode().ToString()))) return "{}";

            if (evt == "permission") return Permission(c, d, ag);

            Sess parsed = null;
            if (evt == "stop")
            {
                parsed = new Sess();
                if (ag)
                {
                    if (d.ContainsKey("cancelled")) Transcript.FillFromText(parsed, L.T("Cancelado.", "Cancelled."));
                    else Antigravity.Fill(parsed, U.Str(d, "transcript_path"));
                }
                else if (U.Str(d, "agent") == "codex") Transcript.FillFromText(parsed, U.Str(d, "last_assistant_message"));
                else Transcript.Fill(parsed, U.Str(d, "transcript_path"), U.Str(d, "last_assistant_message"));
            }
            ui.Post(delegate { ui.OnEvent(evt, d, parsed); });
            return "{}";
        }

        string Permission(TcpClient c, Dictionary<string, object> d, bool ag)
        {
            string tool = U.Str(d, "tool_name");
            if (tool == "AskUserQuestion" || !ui.Cfg.NotifyPermission) return "{}";
            var ti = U.Obj(d, "tool_input");
            var req = new PermReq();
            req.SessionId = U.Str(d, "session_id");
            req.Agent = ag ? "antigravity" : (U.Str(d, "agent").Length > 0 ? U.Str(d, "agent") : "claude");
            req.Tool = ag && tool == "run_command" ? L.T("o terminal", "the terminal") : tool;
            req.Description = U.Str(ti, "description");
            req.Summary = Summarize(tool, ti);
            string cwd = U.Str(d, "cwd").TrimEnd('\\', '/');
            req.Project = cwd.Length > 0 ? Path.GetFileName(cwd) : "";
            req.WallTs = U.Wall();
            req.Started = U.Ms();
            req.Deadline = req.Started + Math.Max(5, ui.Cfg.PermissionTimeoutSec) * 1000L;

            ui.Post(delegate { ui.AddPerm(req); });
            while (!req.Ev.WaitOne(300))
            {
                if (U.Ms() >= req.Deadline) break;
                try { if (c.Client.Poll(0, SelectMode.SelectRead) && c.Client.Available == 0) break; }  // Claude gave up
                catch { break; }
            }
            string r = req.Result ?? "pass";
            ui.Post(delegate { ui.RemovePerm(req); });

            if (ag)
            {
                // Antigravity PreToolUse: auto_approve skips its own prompt, deny blocks, {} = its normal flow
                if (r == "allow") return "{\"decision\":\"auto_approve\"}";
                if (r == "deny") return "{\"decision\":\"deny\",\"reason\":\"" + L.T("O utilizador rejeitou este comando na notificação.", "The user denied this command from the notifier.") + "\"}";
                return "{}";
            }
            if (r == "allow")
                return "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"allow\"}}}";
            if (r == "deny")
                return "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"deny\",\"message\":\"" + L.T("O utilizador rejeitou este pedido na notificação.", "The user denied this request from the notifier.") + "\"}}}";
            return "{}";  // no decision: Claude Code shows its normal permission prompt
        }

        static string Summarize(string tool, Dictionary<string, object> ti)
        {
            if (ti == null) return tool;
            foreach (var k in new[] { "command", "CommandLine", "file_path", "TargetFile", "AbsolutePath", "notebook_path", "url", "Url", "pattern", "query", "Query", "path" })
            {
                string v = U.Str(ti, k);
                if (v.Length > 0) return U.Trunc(v, 1200);
            }
            try { return U.Trunc(U.Pretty(ti).Trim(), 1200); } catch { return tool; }
        }
    }

    // ================================================================ progress (Claude's own task list)
    static class Progress
    {
        public static bool Apply(Sess s, string tool, Dictionary<string, object> ti)
        {
            if (ti == null) return false;
            object o;
            if (tool == "TodoWrite" && ti.TryGetValue("todos", out o) && o is ArrayList)
            {
                Replace(s, (ArrayList)o, "content");
                return true;
            }
            if (!tool.EndsWith("update_plan")) return false;
            if (ti.TryGetValue("items", out o) && o is ArrayList) { Replace(s, (ArrayList)o, "content"); return true; }
            var st = s.StepStatus;
            if (st.Count == 0) return false;
            object adv; ti.TryGetValue("advance", out adv);
            if (adv is bool && (bool)adv)
            {
                int i = st.IndexOf("in_progress");
                if (i >= 0) st[i] = "completed";
                int j = st.IndexOf("pending");
                if (j >= 0) st[j] = "in_progress";
            }
            if (ti.TryGetValue("done", out o) && o is ArrayList)
                foreach (var n in (ArrayList)o) { int k = Convert.ToInt32(n) - 1; if (k >= 0 && k < st.Count) st[k] = "completed"; }
            if (ti.TryGetValue("start", out o) && o != null)
            {
                int k = Convert.ToInt32(o) - 1;
                if (k >= 0 && k < st.Count) { for (int i = 0; i < st.Count; i++) if (st[i] == "in_progress") st[i] = "pending"; st[k] = "in_progress"; }
            }
            return true;
        }

        static void Replace(Sess s, ArrayList items, string key)
        {
            s.StepNames.Clear(); s.StepStatus.Clear();
            foreach (var it in items)
            {
                var d = it as Dictionary<string, object>;
                if (d == null) continue;
                string name = U.Str(d, key);
                if (name.Length == 0) name = U.Str(d, "activeForm");
                s.StepNames.Add(name);
                s.StepStatus.Add(U.Str(d, "status"));
            }
        }

        public static void Describe(Sess s, out float frac, out string text)
        {
            frac = -1; text = "";
            int n = s.StepStatus.Count;
            if (n == 0) return;
            int done = 0, cur = -1;
            for (int i = 0; i < n; i++) { if (s.StepStatus[i] == "completed") done++; else if (s.StepStatus[i] == "in_progress" && cur < 0) cur = i; }
            frac = done / (float)n;
            if (done == n) { text = L.T("Todos os passos feitos", "All steps done") + " (" + n + ")"; return; }
            int shown = cur >= 0 ? cur + 1 : Math.Min(n, done + 1);
            string name = cur >= 0 ? s.StepNames[cur] : "";
            text = L.T("Passo ", "Step ") + shown + L.T(" de ", " of ") + n + (name.Length > 0 ? "  ·  " + name : "");
        }
    }

    // ================================================================ human description of a tool call
    static class Activity
    {
        static string FileName(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            try { return Path.GetFileName(p.TrimEnd('/', '\\')); } catch { return p; }
        }
        static string One(string s, int n) { return U.Trunc(U.Clean(s).Replace("\r", " ").Replace("\n", " ").Trim(), n); }

        public static string Describe(string tool, Dictionary<string, object> ti)
        {
            Func<string, string> a = k => ti == null ? "" : U.Str(ti, k);
            if (tool == "apply_patch")
            {
                var m = Regex.Match(a("command") + a("input"), @"\*\*\* (Add|Update|Delete) File: *([^\r\n]+)");
                if (m.Success)
                    return (m.Groups[1].Value == "Add" ? L.T("A escrever ", "Writing ") : m.Groups[1].Value == "Delete" ? L.T("A apagar ", "Deleting ") : L.T("A editar ", "Editing ")) + FileName(m.Groups[2].Value.Trim());
                return L.T("A editar ficheiros", "Editing files");
            }
            switch (tool)
            {
                case "Bash":
                case "PowerShell":
                {
                    string desc = a("description");
                    return desc.Length > 0 ? One(desc, 70) : L.T("A correr: ", "Running: ") + One(a("command"), 60);
                }
                case "Read": return L.T("A ler ", "Reading ") + FileName(a("file_path"));
                case "Edit":
                case "MultiEdit": return L.T("A editar ", "Editing ") + FileName(a("file_path"));
                case "Write": return L.T("A escrever ", "Writing ") + FileName(a("file_path"));
                case "NotebookEdit": return L.T("A editar ", "Editing ") + FileName(a("notebook_path"));
                case "Grep": return L.T("A procurar “", "Searching “") + One(a("pattern"), 40) + "”";
                case "Glob": return L.T("A procurar ficheiros ", "Finding files ") + One(a("pattern"), 40);
                case "WebSearch": return L.T("A pesquisar na web: ", "Searching the web: ") + One(a("query"), 50);
                case "WebFetch":
                {
                    string host = a("url");
                    try { host = new Uri(host).Host; } catch { }
                    return L.T("A abrir ", "Opening ") + host;
                }
                case "Task":
                case "Agent": return L.T("Subagente: ", "Subagent: ") + One(a("description").Length > 0 ? a("description") : a("prompt"), 60);
                case "TodoWrite": return L.T("A atualizar a lista de tarefas", "Updating the task list");
                case "Skill": return L.T("A usar a skill ", "Using skill ") + a("skill");
                case "ToolSearch": return L.T("A carregar ferramentas", "Loading tools");
            }
            if (ti != null && (tool.Contains("_") || tool == tool.ToLowerInvariant()) && !tool.StartsWith("mcp__"))
            {
                // Antigravity tool names (run_command, view_file, write_to_file, replace_file_content, grep_search…)
                string file = "", q = "";
                foreach (var k in new[] { "TargetFile", "AbsolutePath", "FilePath", "File", "Path", "SearchPath", "DirectoryPath" }) { if (a(k).Length > 0) { file = a(k); break; } }
                foreach (var k in new[] { "CommandLine", "Query", "SearchQuery", "Pattern", "Url" }) { if (a(k).Length > 0) { q = a(k); break; } }
                string n = tool.ToLowerInvariant();
                if (n.Contains("command")) return L.T("A correr: ", "Running: ") + One(q, 60);
                if (n.Contains("view") || n.Contains("read")) return L.T("A ler ", "Reading ") + FileName(file);
                if (n.Contains("write") || n.Contains("create")) return L.T("A escrever ", "Writing ") + FileName(file);
                if (n.Contains("replace") || n.Contains("edit")) return L.T("A editar ", "Editing ") + FileName(file);
                if (n.Contains("search") || n.Contains("grep") || n.Contains("find")) return L.T("A procurar ", "Searching ") + One(q.Length > 0 ? q : FileName(file), 40);
                if (n.Contains("browser")) return L.T("A usar o browser", "Using the browser");
                if (n.Contains("task")) return L.T("A atualizar tarefas", "Updating tasks");
                if (n.Contains("subagent")) return L.T("Subagente", "Subagent");
            }
            if (tool.StartsWith("mcp__"))
            {
                if (tool.Contains("update_plan")) return L.T("A atualizar o plano", "Updating the plan");
                if (tool.Contains("wrap_up")) return L.T("A terminar", "Wrapping up");
                var parts = tool.Split(new[] { "__" }, StringSplitOptions.None);
                string name = parts[parts.Length - 1].Replace('_', ' ');
                if (tool.Contains("computer-use") || tool.Contains("Browser")) return L.T("A usar o ecrã: ", "Using the screen: ") + name;
                return name;
            }
            return tool;
        }
    }

    // ================================================================ native
    static class N
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT dst, ref SIZE size, IntPtr hdcSrc, ref POINT src, int key, ref BLEND blend, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
        [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] public static extern bool SetBrushOrgEx(IntPtr hdc, int x, int y, IntPtr prev);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
    }

    // ================================================================ the island
    class Island : Form
    {
        public Config Cfg;
        Server server;
        DateTime cfgStamp;

        // theme
        bool light;
        Color Bg, Fg, Fg2, BodyC, BtnC, CodeC, Edge;
        static readonly Color Orange = Color.FromArgb(217, 119, 87);
        static readonly Color AgAccent = Color.FromArgb(124, 131, 255);
        string curAgent = "claude";
        static readonly Color CxAccent = Color.FromArgb(52, 190, 160);
        Color Accent { get { return curAgent == "antigravity" ? AgAccent : curAgent == "codex" ? CxAccent : Orange; } }
        static readonly Color Amber = Color.FromArgb(236, 172, 62);
        static readonly Color Blue = Color.FromArgb(96, 146, 255);
        static readonly Color Green = Color.FromArgb(82, 196, 120);
        static readonly Color Red = Color.FromArgb(236, 92, 92);
        static readonly Color Gray = Color.FromArgb(128, 128, 134);

        readonly float S, M, MINI;
        Font fHead, fTitle, fBody, fAsk, fBtn, fCode;
        Bitmap mgBmp; Graphics mg;
        readonly StringFormat sfWrap, sfLine;

        readonly Dictionary<string, Sess> sessions = new Dictionary<string, Sess>();
        readonly List<PermReq> perms = new List<PermReq>();

        // animation
        float curW, curH, curR, fromW, fromH, fromR, toW, toH, toR;
        long morphT0 = -1; int morphDur = 300;
        View view, oldView; long swapT0 = -1;
        Color colFrom = Color.Gray, colTo = Color.Gray; long colT0 = -1;
        Color rippleCol; long rippleT0 = -1;
        bool expanded, autoOpened, details, hover;
        long collapseAt;
        string lastNotifyKey = "";
        float lastOx, lastOy;
        string hoverAction;
        string pendingSound; string lastFocusKey;
        string pick;                 // session chosen with the ‹ › arrows (null = automatic)
        int orderSeq;
        bool suppressNotify;
        bool replyMode; string replySid; ReplyBox replyBox;
        bool dnd;                    // a full-screen app is in front
        Color FieldC;
        Font fBadge;
        Bitmap glass; Rectangle glassRect; int glassVer;
        // cached card body (everything but the breathing bubble) so idle frames only repaint the bubble
        Bitmap cardCache; string cacheKey; bool skipDot; PointF dotPos; Color dotCol; float dotA; string dotState;
        System.Windows.Forms.Timer glassTimer;
        N.POINT lastDst; int lastWW, lastWH;

        // surface
        IntPtr memDC = IntPtr.Zero, dib = IntPtr.Zero, oldObj = IntPtr.Zero, bits;
        int capW, capH;
        Bitmap surf;

        readonly System.Windows.Forms.Timer anim, house;
        readonly ContextMenuStrip menu;
        readonly NotifyIcon tray;
        IntPtr trayHandle = IntPtr.Zero;
        Color trayColor = Color.Empty;
        ToolStripMenuItem miPin, miSounds, miStartup, miIsland, miTransp, miVolume, miQuiet, miAutoSend;

        float P(float v) { return v * S; }

        public Island()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
            M = P(18); MINI = P(32);
            Cfg = Config.Load();
            L.Set(Cfg.Language);
            cfgStamp = File.GetLastWriteTimeUtc(Config.FilePath);
            ApplyTheme();

            fHead = Fonts.Regular(P(11f));
            fTitle = Fonts.Semibold(P(13.5f), true);
            fBody = Fonts.Regular(P(12.5f));
            fAsk = Fonts.Semibold(P(12.5f), false);
            fBtn = Fonts.Semibold(P(12f), false);
            fCode = new Font("Consolas", P(11.5f), FontStyle.Regular, GraphicsUnit.Pixel);
            fBadge = Fonts.Semibold(P(8.5f), false);
            sfWrap = new StringFormat(); sfWrap.Trimming = StringTrimming.EllipsisWord; sfWrap.FormatFlags = StringFormatFlags.LineLimit;
            sfLine = new StringFormat(); sfLine.Trimming = StringTrimming.EllipsisCharacter; sfLine.FormatFlags = StringFormatFlags.NoWrap;
            sfLine.LineAlignment = StringAlignment.Center;
            mgBmp = new Bitmap(4, 4);
            mg = Graphics.FromImage(mgBmp);
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "PopAI";
            curW = curH = toW = toH = MINI; curR = toR = MINI / 2;

            menu = new ContextMenuStrip();
            miPin = new ToolStripMenuItem(L.T("Manter aberto", "Keep open"), null, delegate { Cfg.Pinned = !Cfg.Pinned; Cfg.Save(); SyncMenu(); if (Cfg.Pinned) Expand(false); else MaybeCollapse(); });
            miSounds = new ToolStripMenuItem(L.T("Sons", "Sounds"), null, delegate { Cfg.Sounds = !Cfg.Sounds; Cfg.Save(); SyncMenu(); });
            miStartup = new ToolStripMenuItem(L.T("Iniciar com o Windows", "Start with Windows"), null, delegate { Cfg.StartWithWindows = !Cfg.StartWithWindows; Cfg.Save(); Startup.Apply(Cfg.StartWithWindows); SyncMenu(); });
            menu.Items.Add(miPin);
            menu.Items.Add(miSounds);
            menu.Items.Add(miStartup);
            miIsland = new ToolStripMenuItem(L.T("Mostrar ícone no ecrã", "Show the ball on screen"), null, delegate { Cfg.ShowIsland = !Cfg.ShowIsland; Cfg.Save(); SyncMenu(); Kick(); Render(); });
            menu.Items.Insert(0, miIsland);
            var miTr = new ToolStripMenuItem(L.T("Transparência", "Transparency"));
            foreach (var o in new[] { new object[] { L.T("Pouca", "Low"), 82 }, new object[] { L.T("Média", "Medium"), 66 }, new object[] { L.T("Muita", "High"), 50 } })
            {
                int val = (int)o[1];
                var it = new ToolStripMenuItem((string)o[0], null, delegate { Cfg.GlassTint = val; Cfg.Save(); SyncMenu(); Kick(); });
                it.Tag = val; miTr.DropDownItems.Add(it);
            }
            menu.Items.Add(miTr); miTransp = miTr;
            miQuiet = new ToolStripMenuItem(L.T("Não incomodar em ecrã inteiro", "Do not disturb in full screen"), null, delegate { Cfg.QuietFullscreen = !Cfg.QuietFullscreen; Cfg.Save(); SyncMenu(); });
            menu.Items.Add(miQuiet);
            miAutoSend = new ToolStripMenuItem(L.T("Enviar respostas automaticamente", "Send replies automatically"), null, delegate { Cfg.AutoSend = !Cfg.AutoSend; Cfg.Save(); SyncMenu(); });
            menu.Items.Add(miAutoSend);
            menu.Items.Add(L.T("Repor posição da bola", "Reset ball position"), null, delegate { Cfg.OffX = 0; Cfg.OffY = 0; Cfg.Save(); Kick(); Render(); });
            var miVol = new ToolStripMenuItem(L.T("Volume do som", "Sound volume"));
            foreach (int vv in new[] { 0, 10, 18, 30, 50 })
            {
                int val = vv;
                var it = new ToolStripMenuItem(vv == 0 ? L.T("Sem som", "Mute") : vv + "%", null, delegate { Cfg.SoundVolume = val; Cfg.Sounds = val > 0; Cfg.Save(); SyncMenu(); if (val > 0) Chime.Play(val, "done"); });
                it.Tag = val; miVol.DropDownItems.Add(it);
            }
            menu.Items.Add(miVol); miVolume = miVol;
            menu.Items.Add(L.T("Definições…", "Settings…"), null, delegate { OpenSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("Desinstalar…", "Uninstall…"), null, delegate { Uninstall(); });
            menu.Items.Add(L.T("Sair", "Quit"), null, delegate { Quit(); });
            SyncMenu();

            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate (object o, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { if (expanded) Collapse(); else Expand(false); }
            };
            tray.Visible = Cfg.TrayIcon;

            anim = new System.Windows.Forms.Timer(); anim.Interval = 15; anim.Tick += delegate { Tick(); };
            house = new System.Windows.Forms.Timer(); house.Interval = 1000; house.Tick += delegate { Housekeeping(); };
            glassTimer = new System.Windows.Forms.Timer(); glassTimer.Interval = 66;
            glassTimer.Tick += delegate
            {
                if (view == null || ((!Cfg.ShowIsland || dnd) && !expanded)) { glassWanted = false; return; }
                CaptureGlass(Math.Max(curH, expanded ? view.H : MINI));
            };
            glassTimer.Start();
            var gt = new Thread(GlassLoop); gt.IsBackground = true; gt.Priority = ThreadPriority.BelowNormal; gt.Start();
        }

        void SyncMenu()
        {
            miPin.Checked = Cfg.Pinned; miSounds.Checked = Cfg.Sounds; miStartup.Checked = Cfg.StartWithWindows;
            if (miIsland != null) miIsland.Checked = Cfg.ShowIsland;
            if (miQuiet != null) miQuiet.Checked = Cfg.QuietFullscreen;
            if (miAutoSend != null) miAutoSend.Checked = Cfg.AutoSend;
            if (miTransp != null) foreach (ToolStripMenuItem it in miTransp.DropDownItems) it.Checked = (int)it.Tag == Cfg.GlassTint;
            if (miVolume != null) foreach (ToolStripMenuItem it in miVolume.DropDownItems) it.Checked = (int)it.Tag == (Cfg.Sounds ? Cfg.SoundVolume : 0);
        }

        void ApplyTheme()
        {
            light = Cfg.Theme == "light";
            if (Cfg.Theme == "auto")
            {
                try
                {
                    object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
                    light = v is int && (int)v == 1;
                }
                catch { }
            }
            if (light)
            {
                Bg = Color.FromArgb(255, 246, 246, 248); Fg = Color.FromArgb(17, 17, 19); Fg2 = Color.FromArgb(110, 110, 116);
                BodyC = Color.FromArgb(44, 44, 48); BtnC = Color.FromArgb(24, 0, 0, 0); CodeC = Color.FromArgb(16, 0, 0, 0);
                Edge = Color.FromArgb(70, 255, 255, 255);
                FieldC = Color.FromArgb(255, 255, 255, 255);
            }
            else
            {
                Bg = Color.FromArgb(255, 26, 26, 30); Fg = Color.FromArgb(250, 250, 252); Fg2 = Color.FromArgb(168, 168, 176);
                BodyC = Color.FromArgb(222, 222, 228); BtnC = Color.FromArgb(40, 255, 255, 255); CodeC = Color.FromArgb(80, 0, 0, 0);
                Edge = Color.FromArgb(46, 255, 255, 255);
                FieldC = Color.FromArgb(255, 40, 40, 45);
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8;  // LAYERED | TOOLWINDOW | NOACTIVATE | TOPMOST
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (Cfg.Glass && Cfg.HideFromCapture) { try { N.SetWindowDisplayAffinity(Handle, 0x11); } catch { } }
            server = new Server(this);
            if (!server.Start(Cfg.Port))
            {
                var s = Get("notifier");
                s.Project = "notifier"; s.State = "error"; s.Ts = U.Wall();
                s.Message = L.T("A porta " + Cfg.Port + " já está ocupada. Muda \"Port\" na configuração.", "Port " + Cfg.Port + " is already in use. Change \"Port\" in the settings.");
            }
            if (Cfg.StartWithWindows) Startup.Apply(true);
            house.Start();
            ModelChanged();
            Render();
        }

        public void Post(MethodInvoker a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { }
        }

        SettingsForm settingsForm;
        public void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed) { settingsForm.Activate(); return; }
            settingsForm = new SettingsForm(this);
            settingsForm.Show();
        }

        // the settings window changed Cfg: save it and apply it here without waiting for the file watcher
        public void ConfigChanged()
        {
            Cfg.Save();
            try { cfgStamp = File.GetLastWriteTimeUtc(Config.FilePath); } catch { }
            L.Set(Cfg.Language); ApplyTheme(); SyncMenu(); tray.Visible = Cfg.TrayIcon;
            Startup.Apply(Cfg.StartWithWindows);
            view = BuildView(FocusSession()); Retarget(); Kick(); Render();
        }

        public void RequestUninstall() { Uninstall(); }

        public void SettingsShot(string file)
        {
            OpenSettings();
            var f = settingsForm;
            var b = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
            b.Save(file, ImageFormat.Png); b.Dispose();
        }

        void Uninstall()
        {
            var r = MessageBox.Show(L.T("Remover o PopAI?\n\n• tira os hooks do ~/.claude/settings.json\n• tira o arranque com o Windows e os atalhos (ambiente de trabalho e menu Iniciar)\n• fecha a app\n\nOs ficheiros em " + Program.BaseDir + " ficam, podes apagá-los depois.",
                "Remove PopAI?\n\n• removes its hooks from ~/.claude/settings.json\n• removes start-with-Windows and the shortcuts (desktop and Start menu)\n• closes the app\n\nThe files in " + Program.BaseDir + " stay; you can delete them afterwards."),
                "PopAI", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            try { Installer.Uninstall(); } catch (Exception ex) { U.Log("uninstall: " + ex.Message); }
            Quit();
        }

        public void DebugAct(string a) { if (!expanded) Expand(false); Act(a); }

        public void ShowFromLauncher()
        {
            Cfg.ShowIsland = true; Cfg.Save(); SyncMenu();
            Expand(false);
        }

        void Quit()
        {
            foreach (var p in perms.ToArray()) { p.Result = "pass"; p.Ev.Set(); }
            tray.Visible = false;
            Application.Exit();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tray.Visible = false;
            base.OnFormClosed(e);
        }

        // ============================================================ events
        Sess Get(string sid)
        {
            if (string.IsNullOrEmpty(sid)) sid = "default";
            Sess s;
            if (!sessions.TryGetValue(sid, out s)) { s = new Sess(); s.Id = sid; s.Ts = U.Wall(); s.Order = ++orderSeq; sessions[sid] = s; }
            return s;
        }

        public void OnEvent(string evt, Dictionary<string, object> d, Sess parsed)
        {
            string sid = U.Str(d, "session_id");
            if (evt == "end")
            {
                if (sid.Length == 0) sid = "default";
                sessions.Remove(sid);
                PassPerms(sid);
                ModelChanged();
                return;
            }
            var s = Get(sid);
            string cwd = U.Str(d, "cwd").TrimEnd('\\', '/');
            if (cwd.Length > 0) s.Project = Path.GetFileName(cwd);
            string tpath = U.Str(d, "transcript_path");
            if (tpath.Length > 0) s.TranscriptPath = tpath;
            if (U.Str(d, "agent").Length > 0) s.Agent = U.Str(d, "agent");
            long now = U.Wall();
            // something that needs you in another conversation wins over the one you were browsing
            if (pick != null && pick != s.Id && (evt == "ask" || evt == "notify" || evt == "stop" || evt == "stopfail")) pick = null;

            switch (evt)
            {
                case "start":
                    break;
                case "prompt":
                    s.State = "working"; s.Message = U.Trunc(U.Clean(U.Str(d, "prompt")), 400);
                    s.Detail = ""; s.Ask = ""; s.Actions.Clear(); s.ErrorDetails = ""; s.Dismissed = false; s.Ts = now;
                    s.WorkStart = now; s.StepNames.Clear(); s.StepStatus.Clear();
                    break;
                case "pre":     // PreToolUse: what it is doing right now
                {
                    string tn = U.Str(d, "tool_name");
                    if (tn == "AskUserQuestion" || tn == "ExitPlanMode") break;   // handled by "ask"
                    if (s.State == "input" || s.State == "error") break;
                    if (s.State != "working") { s.State = "working"; s.Ask = ""; s.Actions.Clear(); s.Dismissed = false; s.Ts = now; }
                    if (s.WorkStart == 0) s.WorkStart = now;
                    Progress.Apply(s, tn, U.Obj(d, "tool_input"));
                    s.Detail = Activity.Describe(tn, U.Obj(d, "tool_input"));
                    if (s.Agent == "antigravity" && tn == "run_command") { s.PendingCmd = s.Detail; s.PendingSince = now; }
                    break;
                }
                case "tool":
                    s.PendingSince = 0;
                    if (s.State != "working") { s.State = "working"; s.Ask = ""; s.Actions.Clear(); s.Dismissed = false; s.Ts = now; }
                    s.Detail = Activity.Describe(U.Str(d, "tool_name"), U.Obj(d, "tool_input"));
                    if (U.Str(d, "hook_event_name") == "PostToolUseFailure") s.Detail += L.T(" (falhou)", " (failed)");
                    break;
                case "ask":
                {
                    s.State = "input"; s.Dismissed = false; s.Ts = now; s.Actions.Clear(); s.Ask = "";
                    if (U.Str(d, "tool_name") == "ExitPlanMode") { s.Message = L.T("Tem um plano pronto para aprovares.", "Has a plan ready for you to approve."); }
                    else
                    {
                        s.Message = L.T("Tem uma pergunta para ti.", "Has a question for you.");
                        try
                        {
                            var qs = U.Obj(d, "tool_input")["questions"] as ArrayList;
                            var q = qs[0] as Dictionary<string, object>;
                            s.Ask = U.Str(q, "question");
                            foreach (Dictionary<string, object> op in (ArrayList)q["options"])
                                if (s.Actions.Count < 3) s.Actions.Add(U.Str(op, "label"));
                        }
                        catch { }
                    }
                    break;
                }
                case "notify":
                {
                    string nt = U.Str(d, "notification_type");
                    if (nt == "idle_prompt" && (s.State == "done" || s.State == "idle" || s.State == "error")) break;
                    if (nt == "permission_prompt" && HasPerm(s.Id)) break;
                    if (nt == "auth_success") break;
                    s.State = "input"; s.Dismissed = false; s.Ts = now; s.Ask = ""; s.Actions.Clear();
                    s.Message = U.Str(d, "message");
                    if (s.Message.Length == 0) s.Message = L.T("O Claude está à espera da tua resposta.", "Claude is waiting for your reply.");
                    break;
                }
                case "stop":
                    s.State = "done"; s.Dismissed = false; s.Ts = now; s.Detail = ""; s.PendingSince = 0;
                    if (parsed != null) { s.Message = parsed.Message; s.Ask = parsed.Ask; s.Actions = parsed.Actions; }
                    PassPerms(s.Id);
                    break;
                case "stopfail":
                {
                    s.State = "error"; s.Dismissed = false; s.Ts = now; s.Ask = ""; s.Actions.Clear();
                    string m = "";
                    foreach (var k in new[] { "error", "error_message", "message", "reason", "error_type" })
                    { m = U.Str(d, k); if (m.Length > 0) break; }
                    s.Message = m.Length > 0 ? U.Trunc(U.Clean(m), 300) : L.T("A execução parou com um erro.", "The run stopped with an error.");
                    var copy = new Dictionary<string, object>(d);
                    copy.Remove("transcript_path"); copy.Remove("session_id");
                    s.ErrorDetails = U.Trunc(U.Pretty(copy).Trim(), 3000);
                    PassPerms(s.Id);
                    break;
                }
            }
            ModelChanged();
        }

        bool HasPerm(string sid) { foreach (var p in perms) if (p.SessionId == sid) return true; return false; }
        PermReq PermFor(string sid) { foreach (var p in perms) if (p.SessionId == sid) return p; return null; }

        void PassPerms(string sid)
        {
            foreach (var p in perms.ToArray())
                if (p.SessionId == sid) { if (p.Result == null) p.Result = "pass"; p.Ev.Set(); perms.Remove(p); }
        }

        public void AddPerm(PermReq r)
        {
            var s = Get(r.SessionId);
            s.Agent = r.Agent;
            if (pick != null && pick != s.Id) pick = null;
            if (r.Project.Length > 0) s.Project = r.Project;
            perms.Add(r);
            
            ModelChanged();
        }

        public void RemovePerm(PermReq r)
        {
            
            if (perms.Remove(r))
            {
                if (r.Result == "allow") { var s = Get(r.SessionId); s.State = "working"; s.Detail = r.Tool; }
                ModelChanged();
            }
        }

        // ============================================================ focus / view
        int Priority(Sess s)
        {
            if (HasPerm(s.Id)) return 5;
            if (s.State == "input" && !s.Dismissed) return 4;
            if (s.State == "error" && !s.Dismissed) return 3;
            // a fresh "done" is news; after its card has had its moment, sessions still working come first
            if (s.State == "done" && !s.Dismissed) return U.Wall() - s.Ts < (Cfg.DoneCollapseSec + 2) * 1000L ? 2 : 0;
            if (s.State == "working") return 1;
            return 0;
        }

        // sessions you can flip through in the card, in the order they appeared
        List<Sess> ActiveList()
        {
            var l = new List<Sess>();
            foreach (var s in sessions.Values) if (s.State != "idle" || HasPerm(s.Id)) l.Add(s);
            l.Sort((a, b) => a.Order.CompareTo(b.Order));
            return l;
        }

        Sess FocusSession()
        {
            Sess ps;
            if (pick != null && sessions.TryGetValue(pick, out ps)) return ps;
            Sess best = null; int bp = -1;
            foreach (var s in sessions.Values)
            {
                int p = Priority(s);
                if (p > bp || (p == bp && s.Ts > best.Ts)) { best = s; bp = p; }
            }
            return best;
        }

        string ViewState(Sess f)
        {
            if (f == null) return "idle";
            if (HasPerm(f.Id)) return "permission";
            if (f.Dismissed && (f.State == "done" || f.State == "error" || f.State == "input")) return "idle";
            return f.State;
        }

        Color StateColor(string st)
        {
            switch (st)
            {
                case "working": return Accent;
                case "input": return Amber;
                case "permission": return Blue;
                case "done": return Green;
                case "error": return Red;
            }
            return Gray;
        }

        View BuildView(Sess f)
        {
            var v = new View();
            v.State = ViewState(f);
            if (f != null)
            {
                v.Project = f.Project;
                v.SessionId = f.Id; v.Agent = f.Agent;
                v.Time = TimeText(f);
                foreach (var s in sessions.Values) if (s != f && Priority(s) >= 2) v.Others++;
                var al = ActiveList();
                v.Count = al.Count; v.Index = al.IndexOf(f) + 1;
                if (v.Index == 0) { v.Count++; v.Index = v.Count; }
            }
            switch (v.State)
            {
                case "permission":
                {
                    var p = PermFor(f.Id);
                    v.Perm = p;
                    v.Title = L.T("Quer usar ", "Wants to use ") + p.Tool;
                    v.Body = p.Description;
                    v.Code = p.Summary;
                    v.Time = U.Ago(p.WallTs);
                    v.Buttons.Add(new Btn { Label = L.T("Autorizar", "Allow"), Action = "allow", Primary = true });
                    v.Buttons.Add(new Btn { Label = L.T("Rejeitar", "Deny"), Action = "deny" });
                    v.Buttons.Add(new Btn { Label = L.T("Na app", "In the app"), Action = "pass" });
                    break;
                }
                case "input":
                    v.Title = L.T("Precisa de ti", "Needs you");
                    v.Body = f.Message; v.Ask = f.Ask;
                    foreach (var a in f.Actions) v.Buttons.Add(new Btn { Label = a, Action = "reply:" + a, Primary = v.Buttons.Count == 0 });
                    v.Buttons.Add(new Btn { Label = L.T("Abrir ", "Open ") + Agents.Name(f.Agent), Action = "open", Primary = v.Buttons.Count == 0 });
                    v.Closable = true; v.CanReply = true;
                    break;
                case "done":
                    v.Title = L.T("Terminou", "Done");
                    v.Body = f.Message; v.Ask = f.Ask;
                    foreach (var a in f.Actions) v.Buttons.Add(new Btn { Label = a, Action = "reply:" + a, Primary = v.Buttons.Count == 0 });
                    if (v.Buttons.Count == 0 && f.Ask.Length > 0) v.Buttons.Add(new Btn { Label = L.T("Sim, faz isso", "Yes, do it"), Action = "reply:" + L.T("Sim, faz isso.", "Yes, do it."), Primary = true });
                    v.Closable = true; v.CanReply = true;
                    break;
                case "error":
                    v.Title = L.T("Erro", "Error");
                    v.Body = f.Message;
                    if (details) v.Code = f.ErrorDetails;
                    if (f.ErrorDetails.Length > 0) v.Buttons.Add(new Btn { Label = details ? L.T("Menos", "Less") : L.T("Detalhes", "Details"), Action = "details", Primary = true });
                    v.Buttons.Add(new Btn { Label = L.T("Dispensar", "Dismiss"), Action = "dismiss", Primary = f.ErrorDetails.Length == 0 });
                    v.Closable = true;
                    break;
                case "working":
                    // title = what it is doing now; body = the task it was given
                    v.Title = f.Detail.Length > 0 ? U.Trunc(f.Detail, 70) : L.T("A trabalhar", "Working");
                    v.Body = f.Message.Length > 0 ? L.T("Tarefa: ", "Task: ") + U.Trunc(f.Message, 150) : L.T("A trabalhar…", "Working…");
                    Progress.Describe(f, out v.Progress, out v.ProgressText);
                    break;
                default:
                    v.Title = L.T("Sem atividade", "No activity");
                    v.Body = sessions.Count == 0 ? L.T("À espera de uma sessão do Claude Code.", "Waiting for a Claude Code session.") : "";
                    break;
            }
            v.Replying = replyMode && v.CanReply && f != null && f.Id == replySid;
            LayoutView(v);
            return v;
        }

        // header time: elapsed while working, "x min ago" otherwise
        string TimeText(Sess f)
        {
            if (f == null) return "";
            if (f.State == "working" && f.WorkStart > 0 && !HasPerm(f.Id))
            {
                long sec = Math.Max(0, (U.Wall() - f.WorkStart) / 1000);
                return sec < 3600 ? (sec / 60) + ":" + (sec % 60).ToString("00") : (sec / 3600) + " h " + (sec % 3600 / 60) + L.T(" min", " min");
            }
            return U.Ago(f.Ts);
        }

        float Measure(string text, Font f, float width, int maxLines, out bool truncated)
        {
            SizeF full = mg.MeasureString(text, f, (int)width, sfWrap);
            float lh = f.GetHeight(mg);
            float lim = lh * maxLines;
            truncated = full.Height > lim + 3;
            return (float)Math.Ceiling(Math.Min(full.Height, lim)) + 1;
        }

        void LayoutView(View v)
        {
            float W = P(Cfg.Width), pad = P(14), tw = W - 2 * pad;
            bool t1 = false, t2 = false, t3 = false;
            float y = P(13) + P(18);   // header
            y += P(8);
            v.TitleCY = y + P(10);
            y += P(22);
            if (v.Body.Length > 0)
            {
                float h = Measure(v.Body, fBody, tw, details ? 14 : 2, out t1);
                v.BodyR = new RectangleF(pad, y + P(1), tw, h);
                y += h + P(4);
            }
            if (v.Code.Length > 0)
            {
                float h = Measure(v.Code, fCode, tw - P(16), details ? 18 : 3, out t2);
                v.CodeR = new RectangleF(pad, y + P(3), tw, h + P(12));
                y += h + P(12) + P(8);
            }
            if (v.Ask.Length > 0)
            {
                float h = Measure(v.Ask, fAsk, tw, details ? 8 : 3, out t3);
                v.AskR = new RectangleF(pad, y + P(3), tw, h);
                y += h + P(6);
            }
            if (v.ProgressText.Length > 0)
            {
                v.ProgR = new RectangleF(pad, y + P(4), tw, P(16));
                y += P(4) + P(16) + P(3) + P(3);
            }
            if (v.Replying)
            {
                y += P(6);
                v.InputR = new RectangleF(pad, y, tw, P(32));
                y += P(32);
            }
            v.CanDetails = t1 || t2 || t3 || (details && v.State != "error");
            if (v.Buttons.Count > 0)
            {
                y += P(6);
                float x = pad, bh = P(27);
                foreach (var b in v.Buttons)
                {
                    float bw = (float)Math.Ceiling(mg.MeasureString(b.Label, fBtn).Width) + P(22);
                    bw = Math.Min(bw, tw);
                    if (x > pad && x + bw > W - pad) { x = pad; y += bh + P(6); }
                    b.R = new RectangleF(x, y, bw, bh);
                    x += bw + P(6);
                }
                y += bh;
            }
            y += P(14);
            v.H = y;
            float cs = P(18);
            v.CloseR = v.Closable ? new RectangleF(W - pad - cs + P(3), P(13), cs, cs) : RectangleF.Empty;
            float chevX = (v.Closable ? v.CloseR.Left : W - pad + P(3)) - cs - P(2);
            v.ChevR = v.CanDetails ? new RectangleF(chevX, P(13), cs, cs) : RectangleF.Empty;
            float edge = v.CanDetails ? v.ChevR.Left : chevX + cs;
            v.PenR = v.CanReply ? new RectangleF(edge - cs - P(2), P(13), cs, cs) : RectangleF.Empty;
            if (v.CanReply) edge = v.PenR.Left;
            if (v.Count > 1)
            {
                v.NextR = new RectangleF(edge - cs - P(2), P(13), cs, cs);
                float lw = (float)Math.Ceiling(mg.MeasureString(v.Index + "/" + v.Count, fHead).Width);
                v.PrevR = new RectangleF(v.NextR.Left - lw - cs, P(13), cs, cs);
            }
        }

        // ============================================================ state machine
        void ModelChanged()
        {
            long now = U.Ms();
            Sess f = FocusSession();
            curAgent = f != null ? f.Agent : "claude";
            View nv = BuildView(f);
            Color nc = StateColor(nv.State);
            if (nc.ToArgb() != colTo.ToArgb())
            {
                colFrom = CurColor(now); colTo = nc; colT0 = now;
                rippleCol = nc; rippleT0 = now;
            }
            if (expanded && view != null && nv.Signature() != view.Signature()) { oldView = view; swapT0 = now; }
            view = nv;

            
            bool attention = nv.State == "permission" || nv.State == "input" || nv.State == "error" || nv.State == "done";
            string key = (f == null ? "" : f.Id) + "|" + nv.State + "|" + (nv.Perm != null ? nv.Perm.Started : (f == null ? 0 : f.Ts));
            if (suppressNotify) lastNotifyKey = key;
            if (replyMode && (nv.SessionId != replySid || !nv.CanReply)) CloseReply();
            if (attention && key != lastNotifyKey && Wants(nv.State))
            {
                lastNotifyKey = key;
                details = false;
                pendingSound = nv.State == "permission" || nv.State == "input" ? "attention" : nv.State;
                Expand(true);
                collapseAt = nv.State == "done" ? now + Cfg.DoneCollapseSec * 1000L :
                             nv.State == "error" ? now + Cfg.ErrorCollapseSec * 1000L : 0;
                if (nv.State != "done" && nv.State != "error") collapseAt = 0;
                PlaySound();
            }
            else if (!attention && expanded && autoOpened)
            {
                if (hover || Cfg.Pinned) collapseAt = Cfg.Pinned ? 0 : now + 1200;
                else Collapse();
            }
            else if (expanded) Retarget();
            UpdateTray();
            Kick();
        }

        bool Wants(string st)
        {
            if (dnd) return false;
            if (st == "done") return Cfg.NotifyDone;
            if (st == "input") return Cfg.NotifyInput;
            if (st == "permission") return Cfg.NotifyPermission;
            if (st == "error") return Cfg.NotifyError;
            return false;
        }

        void PlaySound()
        {
            if (pendingSound != null && Cfg.Sounds && Cfg.SoundVolume > 0) Chime.Play(Cfg.SoundVolume, pendingSound);
            pendingSound = null;
        }

        void Expand(bool auto)
        {
            autoOpened = auto;
            if (!auto) collapseAt = 0;
            expanded = true;
            Retarget();
        }

        void Retarget()
        {
            if (view == null) return;
            if (!expanded) return;
            CaptureGlass(view.H);
            StartMorph(P(Cfg.Width), view.H, P(22), 340);
        }

        void MaybeCollapse()
        {
            if (Cfg.Pinned || hover) return;
            Collapse();
        }

        void Collapse()
        {
            expanded = false; autoOpened = false; details = false; collapseAt = 0;
            pick = null; CloseReply();
            if (view != null) { view = BuildView(FocusSession()); }
            oldView = null; swapT0 = -1;
            StartMorph(MINI, MINI, MINI / 2, 260);
        }

        void StartMorph(float w, float h, float r, int dur)
        {
            if (Math.Abs(w - toW) < 0.5f && Math.Abs(h - toH) < 0.5f && Math.Abs(r - toR) < 0.5f) return;
            fromW = curW; fromH = curH; fromR = curR;
            toW = w; toH = h; toR = r;
            morphT0 = U.Ms(); morphDur = dur;
            Kick();
        }

        // ============================================================ animation
        static float Clamp(float v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        static float EaseOut(float t) { t = Clamp(t); float u = 1 - t; return 1 - u * u * u; }
        static float EaseInOut(float t) { t = Clamp(t); return t < 0.5f ? 4 * t * t * t : 1 - (float)Math.Pow(-2 * t + 2, 3) / 2; }
        static float Smooth(float t) { t = Clamp(t); return t * t * (3 - 2 * t); }
        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        static Color Mix(Color a, Color b, float t)
        {
            t = Clamp(t);
            return Color.FromArgb((int)Lerp(a.A, b.A, t), (int)Lerp(a.R, b.R, t), (int)Lerp(a.G, b.G, t), (int)Lerp(a.B, b.B, t));
        }
        static Color A(Color c, float a) { return Color.FromArgb((int)(c.A * Clamp(a)), c.R, c.G, c.B); }

        Color CurColor(long now)
        {
            if (colT0 < 0) return colTo;
            return Mix(colFrom, colTo, Smooth((now - colT0) / 520f));
        }

        void Kick()
        {
            if (!anim.Enabled) { anim.Interval = 15; anim.Start(); }
        }

        void Tick()
        {
            long now = U.Ms();
            bool trans = false;
            if (morphT0 >= 0)
            {
                float k = (now - morphT0) / (float)morphDur;
                float e = toW > fromW || toH > fromH ? EaseOut(k) : EaseInOut(k);
                curW = Lerp(fromW, toW, e); curH = Lerp(fromH, toH, e); curR = Lerp(fromR, toR, e);
                if (k >= 1) { morphT0 = -1; curW = toW; curH = toH; curR = toR; } else trans = true;
            }
            if (swapT0 >= 0) { if (now - swapT0 >= 340) { swapT0 = -1; oldView = null; } else trans = true; }
            if (colT0 >= 0) { if (now - colT0 >= 520) colT0 = -1; else trans = true; }
            if (rippleT0 >= 0) { if (now - rippleT0 >= 720) rippleT0 = -1; else trans = true; }

            Render();
            SyncReplyBox();

            bool miniAnim = Cfg.ShowIsland && !dnd && !expanded && morphT0 < 0 && view != null &&
                            (view.State == "working" || view.State == "permission" || view.State == "input");
            bool permTick = expanded && view != null && view.Perm != null;
            bool cardAnim = expanded && morphT0 < 0 && view != null;   // bubble breathing
            int want = trans ? 15 : (miniAnim ? 33 : (cardAnim ? 50 : (permTick ? 200 : 0)));
            if (want == 0) anim.Stop();
            else if (anim.Interval != want) anim.Interval = want;
        }

        void Housekeeping()
        {
            long now = U.Ms();
            if (Cfg.ShowSettingsOnStart)
            {
                Cfg.ShowSettingsOnStart = false; Cfg.Save();
                try { cfgStamp = File.GetLastWriteTimeUtc(Config.FilePath); } catch { }
                OpenSettings();
            }
            if (expanded && collapseAt > 0 && now >= collapseAt && !hover && !Cfg.Pinned) Collapse();
            // reload configuration edited by hand
            try
            {
                var st = File.GetLastWriteTimeUtc(Config.FilePath);
                if (st != cfgStamp)
                {
                    cfgStamp = st;
                    var c = Config.Load();
                    c.Port = Cfg.Port;  // port change needs a restart
                    Cfg = c; L.Set(Cfg.Language); ApplyTheme(); SyncMenu(); tray.Visible = Cfg.TrayIcon;
                    view = BuildView(FocusSession()); Retarget(); Kick();
                }
            }
            catch { }
            // do not disturb while a full-screen app, game or presentation is in front
            bool nd = false;
            if (Cfg.QuietFullscreen)
            {
                int qs;
                try { if (N.SHQueryUserNotificationState(out qs) == 0) nd = qs == 2 || qs == 3 || qs == 4; } catch { }
            }
            if (nd != dnd)
            {
                dnd = nd;
                if (dnd && expanded && !Cfg.Pinned) Collapse();
                if (!dnd) ModelChanged();   // opens only for something that arrived during full screen, not again for what you saw
                Kick();
            }

            // Antigravity has no "needs approval" event: a terminal command that has not started after
            // a while is most likely waiting for you in Antigravity
            long wnow = U.Wall();
            foreach (var se in sessions.Values)
                if (se.Agent == "antigravity" && se.PendingSince > 0 && se.State == "working" && wnow - se.PendingSince > 10000 && !HasPerm(se.Id))
                {
                    se.PendingSince = 0; se.State = "input"; se.Dismissed = false; se.Ts = wnow; se.Ask = ""; se.Actions.Clear();
                    se.Message = L.T("Pode estar à espera da tua aprovação no Antigravity: ", "May be waiting for your approval in Antigravity: ") + se.PendingCmd;
                    ModelChanged();
                }

            // focus can move with time alone (an old "done" gives way to a session that is still working)
            var ff = FocusSession();
            string fk = (ff == null ? "" : ff.Id) + "|" + ViewState(ff);
            if (fk != lastFocusKey) { lastFocusKey = fk; if (morphT0 < 0) ModelChanged(); }
            if (view != null && expanded)
            {
                string t = view.Perm != null ? U.Ago(view.Perm.WallTs) : view.Time;
                var f = FocusSession();
                string nt = f == null ? "" : (view.Perm != null ? U.Ago(view.Perm.WallTs) : TimeText(f));
                if (nt != view.Time) { view.Time = nt; Kick(); }
            }
        }

        // ============================================================ rendering
        void EnsureSurface(int w, int h)
        {
            if (w <= capW && h <= capH && surf != null) return;
            int nw = Math.Max(w, capW), nh = Math.Max(h, capH);
            if (surf != null) { surf.Dispose(); surf = null; }
            if (memDC != IntPtr.Zero) { N.SelectObject(memDC, oldObj); N.DeleteObject(dib); N.DeleteDC(memDC); }
            IntPtr screen = N.GetDC(IntPtr.Zero);
            memDC = N.CreateCompatibleDC(screen);
            N.ReleaseDC(IntPtr.Zero, screen);
            var bi = new N.BITMAPINFOHEADER();
            bi.biSize = Marshal.SizeOf(typeof(N.BITMAPINFOHEADER));
            bi.biWidth = nw; bi.biHeight = -nh; bi.biPlanes = 1; bi.biBitCount = 32;
            dib = N.CreateDIBSection(memDC, ref bi, 0, out bits, IntPtr.Zero, 0);
            oldObj = N.SelectObject(memDC, dib);
            surf = new Bitmap(nw, nh, nw * 4, PixelFormat.Format32bppPArgb, bits);
            capW = nw; capH = nh;
        }

        static GraphicsPath RR(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            rad = Math.Max(0.5f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2));
            float d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void Render()
        {
            if (!IsHandleCreated || view == null) return;
            long now = U.Ms();
            float W = P(Cfg.Width);
            if ((!Cfg.ShowIsland || dnd) && !expanded)
            {
                // hidden: one transparent pixel, nothing on screen (tray icon stays)
                EnsureSurface(1, 1);
                using (var g0 = Graphics.FromImage(surf)) g0.Clear(Color.Transparent);
                var d0 = new N.POINT(0, 0); var s0 = new N.SIZE(1, 1); var p0 = new N.POINT(0, 0);
                var b0 = new N.BLEND(); b0.Alpha = 255; b0.Format = 1;
                N.UpdateLayeredWindow(Handle, IntPtr.Zero, ref d0, ref s0, memDC, ref p0, 0, ref b0, 2);
                return;
            }
            int ww = (int)Math.Ceiling(curW + 2 * M), wh = (int)Math.Ceiling(curH + 2 * M);
            EnsureSurface(ww, wh);
            var shape = new RectangleF(M, M - P(2), curW, curH);
            Color sc = CurColor(now);
            float cardness = Clamp((curW - MINI) / Math.Max(1, W - MINI));
            var dst = Origin(ww, wh, (int)M - (int)P(2));
            lastDst = dst; lastWW = ww; lastWH = wh;

            bool isStatic = expanded && morphT0 < 0 && rippleT0 < 0 && swapT0 < 0 && view.Perm == null
                            && Math.Abs(curW - W) < 0.5f && Math.Abs(curH - view.H) < 0.5f;
            string key = isStatic ? ww + "x" + wh + "|" + dst.X + "," + dst.Y + "|" + glassVer + "|" + hoverAction + "|" + view.Signature()
                                    + "|" + view.Time + "|" + Cfg.GlassTint + "|" + light + "|" + (glass != null) : null;
            if (isStatic && key == cacheKey && cardCache != null)
            {
                using (var g = Graphics.FromImage(surf))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(cardCache, 0, 0);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    DrawBubble(g, dotPos.X, dotPos.Y, dotCol, dotA, dotState);
                }
            }
            else
            {
            skipDot = isStatic;
            using (var g = Graphics.FromImage(surf))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                // soft shadow
                for (int i = 6; i >= 1; i--)
                {
                    var sr = shape; sr.Inflate(P(i * 1.6f), P(i * 1.6f)); sr.Offset(0, P(3));
                    using (var sp = RR(sr, curR + P(i * 1.6f)))
                    using (var sb = new SolidBrush(Color.FromArgb(light ? 5 : 12, 0, 0, 0)))
                        g.FillPath(sb, sp);
                }

                using (var path = RR(shape, curR))
                {
                    g.SetClip(path);
                    if (Cfg.Glass && glass != null)
                    {
                        var gs = g.Save();
                        g.CompositingMode = CompositingMode.SourceCopy;   // plain blit, no blending cost
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.DrawImageUnscaled(glass, glassRect.X - dst.X, glassRect.Y - dst.Y);
                        g.Restore(gs);
                        int ta = (int)(255 * Math.Max(0, Math.Min(100, Cfg.GlassTint)) / 100f);
                        using (var b = new SolidBrush(Color.FromArgb(ta, Bg))) g.FillPath(b, path);
                    }
                    else using (var b = new SolidBrush(Bg)) g.FillPath(b, path);

                    float ox = shape.X + shape.Width / 2 - W / 2, oy = shape.Y;
                    lastOx = ox; lastOy = oy;

                    // "ink in water": the new state colour spreads from the status dot and fades
                    if (rippleT0 >= 0)
                    {
                        float k = (now - rippleT0) / 720f;
                        float e = EaseOut(k);
                        var cMini = new PointF(shape.X + shape.Width / 2, shape.Y + shape.Height / 2);
                        var cCard = new PointF(ox + P(20), oy + view.TitleCY);
                        var c = new PointF(Lerp(cMini.X, cCard.X, cardness), Lerp(cMini.Y, cCard.Y, cardness));
                        float rad = P(12) + e * Math.Max(P(60), (float)Math.Sqrt(shape.Width * shape.Width + shape.Height * shape.Height));
                        using (var gp = new GraphicsPath())
                        {
                            gp.AddEllipse(c.X - rad, c.Y - rad, rad * 2, rad * 2);
                            using (var pb = new PathGradientBrush(gp))
                            {
                                pb.CenterPoint = c;
                                pb.CenterColor = A(rippleCol, (light ? 0.20f : 0.30f) * (1 - Smooth(k)));
                                pb.SurroundColors = new[] { A(rippleCol, 0) };
                                var blend = new Blend(3);
                                blend.Positions = new[] { 0f, 0.6f, 1f };
                                blend.Factors = new[] { 0f, 0.85f, 1f };
                                pb.Blend = blend;
                                g.FillPath(pb, gp);
                            }
                        }
                    }

                    float ca = Smooth((cardness - 0.42f) / 0.58f);
                    if (ca > 0.01f)
                    {
                        if (swapT0 >= 0 && oldView != null)
                        {
                            float k = Smooth((now - swapT0) / 340f);
                            DrawCard(g, oldView, ox, oy - P(4) * k, ca * (1 - k), sc);
                            DrawCard(g, view, ox, oy + P(4) * (1 - k), ca * k, sc);
                        }
                        else DrawCard(g, view, ox, oy, ca, sc);
                    }
                    float ma = 1 - Smooth(cardness / 0.35f);
                    if (ma > 0.01f) DrawMini(g, shape, ma, sc, now);
                    g.ResetClip();
                    using (var pen = new Pen(Edge, Math.Max(1f, P(0.8f)))) g.DrawPath(pen, path);
                }
            }

            skipDot = false;
            if (isStatic)
            {
                if (cardCache == null || cardCache.Width != ww || cardCache.Height != wh)
                {
                    if (cardCache != null) cardCache.Dispose();
                    cardCache = new Bitmap(ww, wh, PixelFormat.Format32bppPArgb);
                }
                using (var cg = Graphics.FromImage(cardCache))
                {
                    cg.CompositingMode = CompositingMode.SourceCopy;
                    cg.DrawImage(surf, new Rectangle(0, 0, ww, wh), 0, 0, ww, wh, GraphicsUnit.Pixel);
                }
                cacheKey = key;
                using (var g = Graphics.FromImage(surf)) { g.SmoothingMode = SmoothingMode.AntiAlias; DrawBubble(g, dotPos.X, dotPos.Y, dotCol, dotA, dotState); }
            }
            else cacheKey = null;
            }

            var size = new N.SIZE(ww, wh);
            var src = new N.POINT(0, 0);
            var bl = new N.BLEND(); bl.Op = 0; bl.Flags = 0; bl.Alpha = 255; bl.Format = 1;
            N.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDC, ref src, 0, ref bl, 2);
        }

        // Window origin: the ball/card is anchored at its (draggable) top-centre point, kept inside the screen.
        N.POINT Origin(int w, int h, int pad)
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int cx = wa.Left + wa.Width / 2 + Cfg.OffX;
            int top = wa.Top + (int)P(Cfg.TopOffset) + Cfg.OffY;
            int x = cx - w / 2, y = top - pad;
            x = Math.Max(wa.Left - pad, Math.Min(x, wa.Right - w + pad));
            y = Math.Max(wa.Top - pad, Math.Min(y, wa.Bottom - h + pad));
            return new N.POINT(x, y);
        }

        // Frosted glass: grab what is behind the card (the card itself is excluded from capture),
        // shrink it a lot and scale it back up = cheap, smooth blur.
        // Frosted glass. A background thread grabs a tiny, box-averaged copy of what is behind the card
        // (the card itself is excluded from capture) and hands it to the UI only when it changed:
        // ~20x/s while the background moves, ~7x/s when it is still. The UI thread never waits for the screen.
        volatile bool glassWanted; Rectangle glassTarget; readonly object glassLock = new object();
        Bitmap glassPending; Rectangle glassPendingRect; long glassSum;

        Rectangle GlassRect(float height)
        {
            int pad = (int)P(6);
            // only the ball's area while it is small (much cheaper), the full card otherwise
            float cw = !expanded && morphT0 < 0 ? MINI : P(Cfg.Width);
            int w = (int)Math.Ceiling(cw) + 2 * pad, h = (int)Math.Ceiling(Math.Max(height, MINI)) + 2 * pad;
            var o = Origin(w, h, pad);
            return new Rectangle(o.X, o.Y, w, h);
        }

        // called on the UI thread: tell the worker where to look (cheap)
        void CaptureGlass(float height)
        {
            if (!Cfg.Glass) { glassWanted = false; return; }
            lock (glassLock) glassTarget = GlassRect(height);
            glassWanted = true;
        }

        void GlassLoop()
        {
            long lastChange = 0; Rectangle lastRect = Rectangle.Empty;
            while (!IsDisposed)
            {
                int sleep = 250;
                try
                {
                    if (glassWanted)
                    {
                        Rectangle r; lock (glassLock) r = glassTarget;
                        int sw = Math.Max(3, r.Width / 14), sh = Math.Max(3, r.Height / 14);
                        var small = new Bitmap(sw, sh, PixelFormat.Format32bppRgb);
                        IntPtr scr = N.GetDC(IntPtr.Zero);
                        try
                        {
                            using (var g = Graphics.FromImage(small))
                            {
                                IntPtr hdc = g.GetHdc();
                                N.SetStretchBltMode(hdc, 4);   // HALFTONE = box average
                                N.SetBrushOrgEx(hdc, 0, 0, IntPtr.Zero);
                                N.StretchBlt(hdc, 0, 0, sw, sh, scr, r.X, r.Y, r.Width, r.Height, 0x00CC0020);
                                g.ReleaseHdc(hdc);
                            }
                        }
                        finally { N.ReleaseDC(IntPtr.Zero, scr); }

                        long sum = 0;
                        var bd = small.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                        try
                        {
                            var px = new int[sw * sh];
                            System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, px, 0, px.Length);
                            for (int i = 0; i < px.Length; i++) sum = sum * 31 + (px[i] & 0xFFFFFF);
                        }
                        finally { small.UnlockBits(bd); }

                        long now = U.Ms();
                        if (sum != glassSum || r != lastRect)
                        {
                            glassSum = sum; lastRect = r; lastChange = now;
                            lock (glassLock)
                            {
                                if (glassPending != null) glassPending.Dispose();
                                glassPending = small; glassPendingRect = r;
                            }
                            small = null;
                            try { BeginInvoke((MethodInvoker)ApplyGlass); } catch { }
                        }
                        if (small != null) small.Dispose();
                        sleep = now - lastChange < 2000 ? 50 : 140;
                    }
                }
                catch (Exception ex) { U.Log("glass: " + ex.Message); sleep = 1000; }
                Thread.Sleep(sleep);
            }
        }

        // UI thread: upscale (= smooth blur) once per change and repaint
        void ApplyGlass()
        {
            Bitmap small; Rectangle r;
            lock (glassLock) { small = glassPending; r = glassPendingRect; glassPending = null; }
            if (small == null) return;
            using (small)
            {
                if (glass == null || glass.Width != r.Width || glass.Height != r.Height)
                {
                    if (glass != null) glass.Dispose();
                    glass = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
                }
                using (var g = Graphics.FromImage(glass))
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    ia.SetColorMatrix(Saturation(1.45f));
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(small, new Rectangle(0, 0, r.Width, r.Height), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, ia);
                }
                glassRect = r; glassVer++;
            }
            if (!anim.Enabled) Render();
        }

        static ColorMatrix Saturation(float sat)
        {
            float lr = 0.2126f * (1 - sat), lg = 0.7152f * (1 - sat), lb = 0.0722f * (1 - sat);
            return new ColorMatrix(new[]
            {
                new[] { lr + sat, lr, lr, 0f, 0f },
                new[] { lg, lg + sat, lg, 0f, 0f },
                new[] { lb, lb, lb + sat, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
        }

        // Debug helper: what is on screen (card over the real background) as a PNG.
        public void SaveSnapshot(string file) { SaveSnapshot(file, false, false); }

        public void SaveSnapshot(string file, bool plain, bool clear)
        {
            if (surf == null) return;
            using (var bmp = new Bitmap(lastWW, lastWH, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    if (clear) { }   // keep the transparency (for compositing demo images)
                    else if (plain)
                        using (var lb = new LinearGradientBrush(new Rectangle(0, 0, lastWW, lastWH), Color.FromArgb(52, 58, 76), Color.FromArgb(24, 26, 34), 60f))
                            g.FillRectangle(lb, 0, 0, lastWW, lastWH);
                    else g.CopyFromScreen(lastDst.X, lastDst.Y, 0, 0, new Size(lastWW, lastWH));
                    g.DrawImage(surf, new Rectangle(0, 0, lastWW, lastWH), 0, 0, lastWW, lastWH, GraphicsUnit.Pixel);
                }
                bmp.Save(file, ImageFormat.Png);
            }
        }

        void DrawLogo(Graphics g, float cx, float cy, float r, Color c, float width) { Logo.Draw(g, cx, cy, r, c, width, curAgent == "antigravity" ? "orbit" : curAgent == "codex" ? "prompt" : Cfg.Logo); }

        void DrawMini(Graphics g, RectangleF shape, float a, Color sc, long now)
        {
            float cx = shape.X + shape.Width / 2, cy = shape.Y + shape.Height / 2;
            DrawLogo(g, cx, cy, P(7), A(Accent, a), P(1.9f));
            string st = view.State;
            if (st == "idle") return;
            float rr = MINI / 2 - P(2.6f);
            var rect = new RectangleF(cx - rr, cy - rr, rr * 2, rr * 2);
            float w = P(2.1f);
            if (st == "working")
            {
                using (var p = new Pen(A(sc, 0.22f * a), w)) g.DrawEllipse(p, rect);
                float ang = (now % 1100) / 1100f * 360f;
                using (var p = new Pen(A(sc, a), w)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawArc(p, rect, ang, 95); }
            }
            else if (st == "permission" || st == "input")
            {
                float k = (float)(0.55 + 0.45 * Math.Sin(now / 1000.0 * Math.PI * 1.4));
                using (var p = new Pen(A(sc, a * k), w)) g.DrawEllipse(p, rect);
            }
            else
            {
                using (var p = new Pen(A(sc, a), w)) g.DrawEllipse(p, rect);
            }
        }

        void DrawChevronLR(Graphics g, RectangleF r, int dir, bool hov, float a)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = P(3.2f);
            using (var pen = new Pen(A(hov ? Fg : Fg2, a), P(1.4f)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] { new PointF(cx - s * 0.5f * dir, cy - s), new PointF(cx + s * 0.5f * dir, cy), new PointF(cx - s * 0.5f * dir, cy + s) });
            }
        }

        // status "bubble": breathes (grows/shrinks) with a soft wobble and a halo
        void DrawBubble(Graphics g, float dcx, float dcy, Color dc, float a, string state)
        {
            double t = U.Ms() / 1000.0;
            float speed = state == "working" ? 1.6f : 1f;
            float breathe = (float)(0.16 * Math.Sin(t * 2.4 * speed) + 0.06 * Math.Sin(t * 5.7 * speed + 1.3));
            float wob = (float)(0.07 * Math.Sin(t * 3.3 * speed + 0.7));
            float br = P(4.2f) * (1 + breathe);
            float rx = br * (1 + wob), ry = br * (1 - wob * 0.8f);
            float halo = br * (1.9f + 0.5f * (float)Math.Sin(t * 2.4 * speed));
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(dcx - halo, dcy - halo, halo * 2, halo * 2);
                using (var pb = new PathGradientBrush(gp))
                {
                    pb.CenterPoint = new PointF(dcx, dcy);
                    pb.CenterColor = A(dc, a * 0.35f);
                    pb.SurroundColors = new[] { A(dc, 0) };
                    g.FillPath(pb, gp);
                }
            }
            using (var db = new SolidBrush(A(dc, a)))
                g.FillEllipse(db, dcx - rx, dcy - ry, rx * 2, ry * 2);
            using (var hb = new SolidBrush(A(Color.White, a * 0.35f)))   // tiny highlight = bubble look
                g.FillEllipse(hb, dcx - rx * 0.45f, dcy - ry * 0.6f, rx * 0.55f, ry * 0.45f);
        }

        void DrawCard(Graphics g, View v, float ox, float oy, float a, Color sc)
        {
            if (a <= 0.01f) return;
            var st = g.Save();
            g.TranslateTransform(ox, oy);
            float W = P(Cfg.Width), pad = P(14);

            // header: app icon + CLAUDE · project
            var ic = new RectangleF(pad, P(13), P(18), P(18));
            using (var ip = RR(ic, P(5)))
            using (var ib = new SolidBrush(A(Accent, a)))
                g.FillPath(ib, ip);
            DrawLogo(g, ic.X + ic.Width / 2, ic.Y + ic.Height / 2, P(5.2f), A(Color.White, a), P(1.35f));

            float right = W - pad;
            if (!v.CloseR.IsEmpty) right = v.CloseR.Left - P(4);
            if (!v.ChevR.IsEmpty) right = v.ChevR.Left - P(2);
            if (!v.PenR.IsEmpty) right = v.PenR.Left - P(2);
            if (!v.PrevR.IsEmpty)
            {
                right = v.PrevR.Left - P(4);
                using (var nb = new SolidBrush(A(Fg2, a)))
                {
                    var sfc = new StringFormat(sfLine); sfc.Alignment = StringAlignment.Center;
                    g.DrawString(v.Index + "/" + v.Count, fHead, nb, new RectangleF(v.PrevR.Right, P(13), v.NextR.Left - v.PrevR.Right, P(18)), sfc);
                }
                DrawChevronLR(g, v.PrevR, -1, hoverAction == "prev" && v == view, a);
                DrawChevronLR(g, v.NextR, 1, hoverAction == "next" && v == view, a);
            }
            if (!v.PenR.IsEmpty)
            {
                var r = v.PenR; bool hov = (hoverAction == "write" && v == view) || v.Replying;
                if (hov) using (var hb = new SolidBrush(A(BtnC, a))) g.FillEllipse(hb, r);
                using (var pen = new Pen(A(hov ? Fg : Fg2, a), P(1.4f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = P(3.6f);
                    g.DrawLine(pen, cx - s, cy + s, cx + s * 0.75f, cy - s * 0.75f);   // pencil
                    g.DrawLine(pen, cx - s, cy + s, cx - s * 0.55f, cy + s * 0.15f);
                    g.DrawLine(pen, cx - s, cy + s, cx - s * 0.15f, cy + s * 0.55f);
                }
            }
            float tw = g.MeasureString(v.Time, fHead).Width;
            using (var b = new SolidBrush(A(Fg2, a)))
            {
                g.DrawString(v.Time, fHead, b, new RectangleF(right - tw, P(13), tw + P(2), P(18)), sfLine);
                string head = Agents.Name(v.Agent).ToUpperInvariant() + (v.Project.Length > 0 ? "  ·  " + v.Project : "");
                g.DrawString(head, fHead, b, new RectangleF(pad + P(26), P(13), right - tw - pad - P(32), P(18)), sfLine);
            }
            if (!v.ChevR.IsEmpty)
            {
                var r = v.ChevR; float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = P(3.2f);
                bool hov = hoverAction == "details";
                using (var pen = new Pen(A(hov ? Fg : Fg2, a), P(1.4f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    float dir = details ? -1 : 1;
                    g.DrawLines(pen, new[] { new PointF(cx - s, cy - s * 0.5f * dir), new PointF(cx, cy + s * 0.5f * dir), new PointF(cx + s, cy - s * 0.5f * dir) });
                }
            }
            if (!v.CloseR.IsEmpty)
            {
                var r = v.CloseR; float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, s = P(3.6f);
                bool hov = hoverAction == "dismiss-x";
                if (hov) using (var hb = new SolidBrush(A(BtnC, a))) g.FillEllipse(hb, r);
                using (var pen = new Pen(A(hov ? Fg : Fg2, a), P(1.4f)))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                    g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
                }
            }

            // status dot + title
            // status "bubble" (drawn separately when the card body is cached)
            float dcx = pad + P(4.5f), dcy = v.TitleCY;
            Color dc = v == view ? sc : StateColor(v.State);
            if (skipDot) { dotPos = new PointF(ox + dcx, oy + dcy); dotCol = dc; dotA = a; dotState = v.State; }
            else DrawBubble(g, dcx, dcy, dc, a, v.State);
            using (var tb = new SolidBrush(A(Fg, a)))
                g.DrawString(v.Title, fTitle, tb, new RectangleF(pad + P(15), dcy - P(11), W - 2 * pad - P(15), P(22)), sfLine);

            if (!v.BodyR.IsEmpty)
                using (var b = new SolidBrush(A(BodyC, a))) g.DrawString(v.Body, fBody, b, v.BodyR, sfWrap);
            if (!v.CodeR.IsEmpty)
            {
                using (var cp = RR(v.CodeR, P(7)))
                using (var cb = new SolidBrush(A(CodeC, a)))
                    g.FillPath(cb, cp);
                var inner = new RectangleF(v.CodeR.X + P(8), v.CodeR.Y + P(6), v.CodeR.Width - P(16), v.CodeR.Height - P(12));
                using (var b = new SolidBrush(A(BodyC, a))) g.DrawString(v.Code, fCode, b, inner, sfWrap);
            }
            if (!v.AskR.IsEmpty)
                using (var b = new SolidBrush(A(Fg, a))) g.DrawString(v.Ask, fAsk, b, v.AskR, sfWrap);
            if (!v.ProgR.IsEmpty)
            {
                using (var b = new SolidBrush(A(Fg2, a))) g.DrawString(v.ProgressText, fHead, b, v.ProgR, sfLine);
                var bar = new RectangleF(v.ProgR.X, v.ProgR.Bottom + P(3), v.ProgR.Width, P(3));
                using (var bp = RR(bar, bar.Height / 2)) using (var bb = new SolidBrush(A(BtnC, a))) g.FillPath(bb, bp);
                if (v.Progress > 0.001f)
                {
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * v.Progress), bar.Height);
                    using (var fp = RR(fill, fill.Height / 2)) using (var fb = new SolidBrush(A(Accent, a))) g.FillPath(fb, fp);
                }
            }
            if (!v.InputR.IsEmpty)
            {
                using (var ip = RR(v.InputR, v.InputR.Height / 2))
                {
                    using (var ib = new SolidBrush(A(FieldC, a))) g.FillPath(ib, ip);
                    using (var pen = new Pen(A(Accent, a * 0.7f), P(1))) g.DrawPath(pen, ip);
                }
                using (var hb = new SolidBrush(A(Fg2, a)))
                {
                    var sfr = new StringFormat(sfLine); sfr.Alignment = StringAlignment.Far;
                    g.DrawString("↵", fBody, hb, new RectangleF(v.InputR.X, v.InputR.Y, v.InputR.Width - P(12), v.InputR.Height), sfr);
                    g.DrawString(ReplyHint(v.Agent), fBody, hb, new RectangleF(v.InputR.X + P(14), v.InputR.Y, v.InputR.Width - P(40), v.InputR.Height), sfLine);
                }
            }

            foreach (var bt in v.Buttons)
            {
                bool hov = hoverAction == bt.Action && v == view;
                Color fill = bt.Primary ? (v.State == "permission" ? Blue : StateColor(v.State) == Gray ? Accent : StateColor(v.State)) : BtnC;
                if (bt.Primary && v.State == "done") fill = Accent;
                if (hov) fill = bt.Primary ? Mix(fill, Color.White, 0.14f) : Mix(fill, light ? Color.Black : Color.White, 0.10f);
                using (var bp = RR(bt.R, bt.R.Height / 2))
                using (var bb = new SolidBrush(A(fill, a)))
                    g.FillPath(bb, bp);
                var sf = new StringFormat(sfLine); sf.Alignment = StringAlignment.Center;
                using (var tb = new SolidBrush(A(bt.Primary ? Color.White : Fg, a)))
                    g.DrawString(bt.Label, fBtn, tb, bt.R, sf);
            }

            // permission countdown: hairline at the bottom
            if (v.Perm != null)
            {
                float total = v.Perm.Deadline - v.Perm.Started;
                float left = Clamp((v.Perm.Deadline - U.Ms()) / Math.Max(1f, total));
                using (var pb = new SolidBrush(A(Blue, a * 0.85f)))
                    g.FillRectangle(pb, 0, v.H - P(2.5f), W * left, P(2.5f));
            }
            g.Restore(st);
        }

        // ============================================================ input
        string HitTest(Point p)
        {
            if (!expanded || morphT0 >= 0 || view == null) return null;
            float x = p.X - lastOx, y = p.Y - lastOy;
            if (view.CloseR.Contains(x, y)) return "dismiss-x";
            if (view.ChevR.Contains(x, y)) return "details";
            if (view.PenR.Contains(x, y)) return "write";
            if (view.PrevR.Contains(x, y)) return "prev";
            if (view.NextR.Contains(x, y)) return "next";
            foreach (var b in view.Buttons) if (b.R.Contains(x, y)) return b.Action;
            return null;
        }

        Point dragStart; int dragOX, dragOY; bool dragArmed, dragging, swallowClick;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !expanded)
            {
                dragArmed = true; dragging = false;
                dragStart = Cursor.Position; dragOX = Cfg.OffX; dragOY = Cfg.OffY;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging) { Cfg.Save(); swallowClick = true; Cursor = Cursors.Default; }
            dragArmed = false; dragging = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragArmed && (e.Button & MouseButtons.Left) != 0)
            {
                var c = Cursor.Position;
                int dx = c.X - dragStart.X, dy = c.Y - dragStart.Y;
                if (!dragging && dx * dx + dy * dy > 16) { dragging = true; Cursor = Cursors.SizeAll; }
                if (dragging) { Cfg.OffX = dragOX + dx; Cfg.OffY = dragOY + dy; CaptureGlass(MINI); Render(); return; }
            }
            string h = HitTest(e.Location);
            if (h != hoverAction) { hoverAction = h; Cursor = h != null ? Cursors.Hand : Cursors.Default; Kick(); }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false; hoverAction = null; Cursor = Cursors.Default; Kick();
            if (expanded && collapseAt > 0 && U.Ms() > collapseAt - 1500) collapseAt = U.Ms() + 1500;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { menu.Show(Cursor.Position); return; }
            if (e.Button != MouseButtons.Left) return;
            if (swallowClick) { swallowClick = false; return; }
            if (!expanded) { Expand(false); return; }
            string h = HitTest(e.Location);
            if (h != null) Act(h);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (expanded && HitTest(e.Location) == null) Collapse();
        }

        void Act(string action)
        {
            var f = FocusSession();
            if (action == "allow" || action == "deny" || action == "pass")
            {
                var p = view.Perm;
                if (p != null) { p.Result = action; p.Ev.Set(); RemovePerm(p); }
                return;
            }
            if (action == "details") { details = !details; collapseAt = 0; view = BuildView(f); Retarget(); Kick(); return; }
            if (action == "dismiss" || action == "dismiss-x")
            {
                if (f != null) { f.Dismissed = true; if (f.State != "working") f.State = "idle"; }
                Collapse(); ModelChanged(); return;
            }
            if (action == "open") { if (f != null && f.Agent != "claude") FocusApp(Agents.Process(f.Agent)); else FocusClaude(); return; }
            if (action == "prev" || action == "next")
            {
                var l = ActiveList();
                if (l.Count < 2) return;
                int i = f == null ? -1 : l.IndexOf(f);
                i = (i + (action == "next" ? 1 : -1) + l.Count) % l.Count;
                pick = l[i].Id; details = false; collapseAt = 0; autoOpened = false;
                suppressNotify = true; ModelChanged(); suppressNotify = false;
                return;
            }
            if (action == "write")
            {
                if (replyMode) { CloseReply(); }
                else { replyMode = true; replySid = f == null ? null : f.Id; pick = replySid; collapseAt = 0; autoOpened = false; }   // pin the conversation while typing
                view = BuildView(f); Retarget(); Kick();
                return;
            }
            if (action.StartsWith("reply:")) SendReply(f, action.Substring(6));
        }

        // ============================================================ replying to Claude
        // The text goes to the conversation's message box in the Claude app. It is sent (Enter) only when
        // the window shows that very conversation (its title matches); otherwise it is only copied.
        void SendReply(Sess f, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); } catch { }
            if (f != null && f.Agent != "claude")
            {
                // no safe way to know which conversation is open there: only copy, do not pull you away
                tray.ShowBalloonTip(3000, Agents.Name(f.Agent), L.T("Resposta copiada, cola com Ctrl+V: ", "Reply copied, paste with Ctrl+V: ") + text, ToolTipIcon.Info);
                return;
            }
            string want = "";
            if (f != null)
            {
                string t = Transcript.Title(f.TranscriptPath);
                if (t.Length > 0) f.Title = t;
                want = f.Title;
            }
            if (want.Length == 0)
            {
                // unknown conversation (e.g. a CLI session in a terminal): do not type into whatever is open
                tray.ShowBalloonTip(3000, "Claude", L.T("Resposta copiada, cola com Ctrl+V: ", "Reply copied, paste with Ctrl+V: ") + text, ToolTipIcon.Info);
                return;
            }
            IntPtr hw = FindAppWindow("claude");
            if (hw == IntPtr.Zero)
            {
                tray.ShowBalloonTip(3000, "Claude", L.T("Resposta copiada: ", "Reply copied: ") + text, ToolTipIcon.Info);
                return;
            }
            claudeWnd = hw;
            if (!SameConversation(WindowTitle(hw), want))
            {
                // another conversation is open: never type into it
                tray.ShowBalloonTip(4000, "Claude", L.T("Abre a conversa “", "Open the conversation “") + want + L.T("” para enviar. A resposta está copiada.", "” to send it. The reply is copied."), ToolTipIcon.Info);
                return;
            }
            if (!Cfg.AutoSend) { PasteInFront(text, want, false); return; }

            // send in the background through the window's accessibility (UI Automation): the window stays where it is
            var th = new Thread(delegate ()
            {
                string r = "fail";
                try { r = BackgroundSend.Send(hw, text); } catch (Exception ex) { U.Log("uia send: " + ex.Message); }
                Post(delegate
                {
                    if (r == "sent") return;
                    if (r == "stuck") { tray.ShowBalloonTip(4000, "Claude", L.T("A resposta está escrita no Claude, falta enviar.", "The reply is typed in Claude, waiting to be sent."), ToolTipIcon.Info); return; }
                    if (r == "draft") { tray.ShowBalloonTip(4000, "Claude", L.T("Já tens texto escrito no Claude, não o apaguei. A resposta está copiada.", "You already have text typed in Claude; it was left alone. The reply is copied."), ToolTipIcon.Info); return; }
                    PasteInFront(text, want, true);   // fallback: the old way, then back to your window
                });
            });
            th.IsBackground = true; th.SetApartmentState(ApartmentState.MTA); th.Start();
        }

        static bool SameConversation(string windowTitle, string want)
        {
            int dash = windowTitle.LastIndexOf(" — ", StringComparison.Ordinal);
            string open = (dash > 0 ? windowTitle.Substring(0, dash) : windowTitle).Trim();
            return want.Length > 0 && open.Length > 0 && (open == want || open.StartsWith(want) || (open.Length >= 12 && want.StartsWith(open)));
        }

        // Brings Claude to the front for a moment, pastes, presses Enter, and puts you back where you were.
        void PasteInFront(string text, string want, bool send)
        {
            IntPtr back = N.GetForegroundWindow();
            if (!FocusClaude())
            {
                tray.ShowBalloonTip(3000, "Claude", L.T("Resposta copiada: ", "Reply copied: ") + text, ToolTipIcon.Info);
                return;
            }
            if (back == claudeWnd) back = IntPtr.Zero;
            bool wasMin = lastFocusWasMin;
            Action goBack = delegate
            {
                if (back == IntPtr.Zero || !N.IsWindowVisible(back)) return;
                if (wasMin) N.ShowWindow(claudeWnd, 6);   // minimise it again
                ForceForeground(back);
            };
            var tm = new System.Windows.Forms.Timer(); tm.Interval = 350;
            tm.Tick += delegate
            {
                tm.Stop(); tm.Dispose();
                if (N.GetForegroundWindow() != claudeWnd || !SameConversation(WindowTitle(claudeWnd), want))
                {
                    goBack();
                    tray.ShowBalloonTip(3000, "Claude", L.T("Resposta copiada, cola com Ctrl+V: ", "Reply copied, paste with Ctrl+V: ") + text, ToolTipIcon.Info);
                    return;
                }
                N.keybd_event(0x11, 0, 0, IntPtr.Zero); N.keybd_event(0x56, 0, 0, IntPtr.Zero);
                N.keybd_event(0x56, 0, 2, IntPtr.Zero); N.keybd_event(0x11, 0, 2, IntPtr.Zero);
                if (!send)
                {
                    tray.ShowBalloonTip(2500, "Claude", L.T("Colado. Carrega em Enter para enviar.", "Pasted. Press Enter to send."), ToolTipIcon.Info);
                    return;
                }
                var t2 = new System.Windows.Forms.Timer(); t2.Interval = 160;
                t2.Tick += delegate
                {
                    t2.Stop(); t2.Dispose();
                    if (N.GetForegroundWindow() != claudeWnd) return;
                    N.keybd_event(0x0D, 0, 0, IntPtr.Zero); N.keybd_event(0x0D, 0, 2, IntPtr.Zero);
                    var t3 = new System.Windows.Forms.Timer(); t3.Interval = 250;
                    t3.Tick += delegate { t3.Stop(); t3.Dispose(); goBack(); };
                    t3.Start();
                };
                t2.Start();
            };
            tm.Start();
        }

        static string WindowTitle(IntPtr h)
        {
            var sb = new StringBuilder(512);
            N.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        void CloseReply()
        {
            if (!replyMode && (replyBox == null || !replyBox.Visible)) return;
            replyMode = false; replySid = null;
            if (replyBox != null && replyBox.Visible) replyBox.Hide();
        }

        // place the real text box over the field drawn in the card, once the card has stopped moving
        void SyncReplyBox()
        {
            if (!replyMode || view == null || view.InputR.IsEmpty || !expanded || morphT0 >= 0)
            {
                if (replyBox != null && replyBox.Visible && !replyMode) replyBox.Hide();
                return;
            }
            if (replyBox == null)
            {
                replyBox = new ReplyBox(fBody, FieldC, Fg, ReplyHint(view.Agent));
                replyBox.Submit += delegate (string text)
                {
                    var target = replySid != null && sessions.ContainsKey(replySid) ? sessions[replySid] : FocusSession();
                    CloseReply();
                    if (view != null) { view = BuildView(FocusSession()); Retarget(); Kick(); }
                    SendReply(target, text);
                };
                replyBox.Cancel += delegate { CloseReply(); if (view != null) { view = BuildView(FocusSession()); Retarget(); Kick(); } };
            }
            replyBox.SetCue(ReplyHint(view.Agent));
            var r = view.InputR;
            int x = lastDst.X + (int)(lastOx + r.X + P(14)), w = (int)(r.Width - P(14) - P(30));
            int h = replyBox.PreferredBoxHeight;
            int y = lastDst.Y + (int)(lastOy + r.Y + (r.Height - h) / 2);
            if (!replyBox.Visible || replyBox.Left != x || replyBox.Top != y || replyBox.Width != w)
                replyBox.Bounds = new Rectangle(x, y, w, h);
            if (!replyBox.Visible)
            {
                replyBox.Show();
                N.SetForegroundWindow(replyBox.Handle);
                replyBox.FocusBox();
            }
        }

        static string ReplyHint(string agent) { string n = Agents.Name(agent); return L.T("Escreve ao " + n + "…", "Message " + n + "…"); }

        static IntPtr claudeWnd;

        static bool FocusClaude() { return FocusApp("claude"); }

        static IntPtr FindAppWindow(string processName)
        {
            foreach (var p in Process.GetProcessesByName(processName))
            {
                try { if (p.MainWindowHandle != IntPtr.Zero && N.IsWindowVisible(p.MainWindowHandle) && p.MainWindowTitle.Length > 0) return p.MainWindowHandle; }
                catch { }
            }
            return IntPtr.Zero;
        }

        static bool FocusApp(string processName)
        {
            IntPtr h = FindAppWindow(processName);
            if (h == IntPtr.Zero) return false;
            claudeWnd = h;
            lastFocusWasMin = N.IsIconic(h);
            if (lastFocusWasMin) N.ShowWindow(h, 9);
            ForceForeground(h);
            return true;
        }

        static bool lastFocusWasMin;

        static void ForceForeground(IntPtr h)
        {
            // No ALT tap: in the Claude app ALT opens the menu bar. The click on the island is the last input,
            // so we may take the foreground; joining the foreground thread's input makes it reliable.
            IntPtr fg = N.GetForegroundWindow();
            uint dummy;
            uint fgThread = fg == IntPtr.Zero ? 0 : N.GetWindowThreadProcessId(fg, out dummy);
            uint me = N.GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && N.AttachThreadInput(me, fgThread, true);
            try { N.BringWindowToTop(h); N.SetForegroundWindow(h); }
            finally { if (attached) N.AttachThreadInput(me, fgThread, false); }
        }

        // ============================================================ tray icon
        void UpdateTray()
        {
            if (view == null) return;
            Color c = StateColor(view.State);
            string tip = "Claude — " + view.Title + (view.Project.Length > 0 ? " · " + view.Project : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (c.ToArgb() == trayColor.ToArgb() && tray.Icon != null) return;
            trayColor = c;
            int sz = (int)Math.Round(16 * S);
            using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float u = sz / 16f;
                    using (var p = RR(new RectangleF(0.5f * u, 0.5f * u, 15 * u, 15 * u), 4 * u))
                    using (var b = new SolidBrush(Accent)) g.FillPath(b, p);
                    DrawLogo(g, 8 * u, 8 * u, 4.6f * u, Color.White, 1.3f * u);
                    if (view.State != "idle")
                    {
                        using (var b = new SolidBrush(c)) g.FillEllipse(b, 9.5f * u, 9.5f * u, 6 * u, 6 * u);
                        using (var pen = new Pen(Color.FromArgb(30, 30, 33), 1.2f * u)) g.DrawEllipse(pen, 9.5f * u, 9.5f * u, 6 * u, 6 * u);
                    }
                }
                IntPtr h = bmp.GetHicon();
                tray.Icon = Icon.FromHandle(h);
                if (trayHandle != IntPtr.Zero) N.DestroyIcon(trayHandle);
                trayHandle = h;
            }
        }
    }

    // ================================================================ start with Windows
    // ================================================================ logo
    static class Logo
    {
        // "island": the app's own mark (a small pill with a dot, like the island itself); "spark": a six-ray burst
        public static void Draw(Graphics g, float cx, float cy, float r, Color c, float width, string style)
        {
            if (style == "spark")
            {
                using (var pen = new Pen(c, width))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    for (int i = 0; i < 6; i++)
                    {
                        double a = Math.PI * i / 6 + Math.PI / 12;
                        float dx = (float)Math.Cos(a) * r, dy = (float)Math.Sin(a) * r;
                        g.DrawLine(pen, cx - dx, cy - dy, cx + dx, cy + dy);
                    }
                }
                return;
            }
            if (style == "prompt")
            {
                // a terminal prompt: chevron and cursor
                using (var pen = new Pen(c, width))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                    float s2 = r * 0.55f;
                    g.DrawLines(pen, new[] { new PointF(cx - r * 0.85f, cy - s2), new PointF(cx - r * 0.85f + s2, cy), new PointF(cx - r * 0.85f, cy + s2) });
                    g.DrawLine(pen, cx + r * 0.05f, cy + s2, cx + r * 0.85f, cy + s2);
                }
                return;
            }
            if (style == "orbit")
            {
                // a dot floating above an arch: "anti-gravity", in the app's own drawing
                using (var pen = new Pen(c, width))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    float ar = r * 0.95f;
                    g.DrawArc(pen, cx - ar, cy - ar * 0.35f, ar * 2, ar * 2, 200, 140);
                }
                float dr2 = r * 0.32f;
                using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - dr2, cy - r * 0.62f - dr2, dr2 * 2, dr2 * 2);
                return;
            }
            float w = r * 2f, h = r * 1.05f;
            var rect = new RectangleF(cx - w / 2, cy - h / 2, w, h);
            using (var gp = new GraphicsPath())
            {
                float d = h;
                gp.AddArc(rect.X, rect.Y, d, d, 90, 180); gp.AddArc(rect.Right - d, rect.Y, d, d, 270, 180); gp.CloseFigure();
                using (var pen = new Pen(c, width)) g.DrawPath(pen, gp);
            }
            float dr = h * 0.2f;
            using (var b = new SolidBrush(c)) g.FillEllipse(b, rect.Right - h / 2 - dr, cy - dr, dr * 2, dr * 2);
        }
    }

    // ================================================================ quick reply text box
    // A small borderless window holding a real TextBox, laid exactly over the field drawn in the card.
    class ReplyBox : Form
    {
        readonly TextBox tb;
        public event Action<string> Submit;
        public event Action Cancel;
        public int PreferredBoxHeight { get { return tb.PreferredHeight; } }

        public ReplyBox(Font font, Color back, Color fore, string cue)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; BackColor = back;
            tb = new TextBox();
            tb.BorderStyle = BorderStyle.None; tb.BackColor = back; tb.ForeColor = fore; tb.Font = font;
            tb.Dock = DockStyle.Fill;
            Controls.Add(tb);
            tb.KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    string t = tb.Text.Trim();
                    if (t.Length > 0) { tb.Text = ""; if (Submit != null) Submit(t); }
                }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; tb.Text = ""; if (Cancel != null) Cancel(); }
            };
            this.cue = cue;
            HandleCreated += delegate { N.SendMessage(tb.Handle, 0x1501, (IntPtr)1, this.cue); };   // EM_SETCUEBANNER (placeholder)
        }

        string cue;
        public void SetCue(string c)
        {
            if (c == cue) return;
            cue = c;
            if (tb.IsHandleCreated) N.SendMessage(tb.Handle, 0x1501, (IntPtr)1, cue);
        }

        protected override bool ShowWithoutActivation { get { return false; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80; return cp; }   // WS_EX_TOOLWINDOW: no taskbar / alt-tab
        }
        public void FocusBox() { Activate(); tb.Focus(); }
    }

    static class Startup
    {
        static string LinkPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "PopAI.lnk"); } }
        public static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PopAI.lnk"); } }
        public static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "PopAI.lnk"); } }
        public static string IconPath { get { return Path.Combine(Config.Dir, "PopAI.ico"); } }

        // shortcuts from before the rename
        public static void RemoveOldLinks()
        {
            foreach (var f in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
                foreach (var n in new[] { "Claude Notifier.lnk", "Code Notifitek.lnk", "PopA.lnk" })
                    try { string l = Path.Combine(Environment.GetFolderPath(f), n); if (File.Exists(l)) File.Delete(l); } catch { }
        }

        public static void Apply(bool on)
        {
            if (!on) { try { if (File.Exists(LinkPath)) File.Delete(LinkPath); } catch { } return; }
            Make(LinkPath, "-Detached");
        }

        public static void Make(string linkPath, string mode)
        {
            try
            {
                WriteIcon(IconPath);
                string LinkPath = linkPath;
                string ps1 = Path.Combine(Program.BaseDir, "PopAI.ps1");
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { LinkPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "conhost.exe") });
                lt.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { "--headless \"" + ps + "\" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\" " + mode });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Program.BaseDir });
                lt.InvokeMember("WindowStyle", BindingFlags.SetProperty, null, lnk, new object[] { 7 });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "PopAI" });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { IconPath + ",0" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            catch (Exception ex) { U.Log("shortcut: " + ex.Message); }
        }

        // .ico with PNG-compressed images (256/48/32/16) of the app logo
        public static void WriteIcon(string path)
        {
            string style = Config.Load().Logo;
            var sizes = new[] { 256, 48, 32, 16 };
            var pngs = new List<byte[]>();
            foreach (int sz in sizes)
            {
                using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        float u = sz / 16f;
                        var r = new RectangleF(0.5f * u, 0.5f * u, 15 * u, 15 * u);
                        using (var gp = new GraphicsPath())
                        {
                            float d = 8 * u; gp.AddArc(r.X, r.Y, d, d, 180, 90); gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90); gp.CloseFigure();
                            using (var lb = new LinearGradientBrush(r, Color.FromArgb(232, 136, 104), Color.FromArgb(200, 100, 70), 90f)) g.FillPath(lb, gp);
                        }
                        Logo.Draw(g, 8 * u, 8 * u, 4.6f * u, Color.White, 1.25f * u, style);
                    }
                    using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var fs = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var b in pngs) w.Write(b);
            }
        }
    }

    // ================================================================ fonts
    static class Fonts
    {
        static HashSet<string> installed;
        static bool Has(string n)
        {
            if (installed == null)
            {
                installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var c = new InstalledFontCollection()) foreach (var f in c.Families) installed.Add(f.Name);
            }
            return installed.Contains(n);
        }
        static Font Make(string fam, float px, FontStyle st) { return new Font(fam, px, st, GraphicsUnit.Pixel); }

        public static Font Regular(float px)
        {
            if (Has("SF Pro Text")) return Make("SF Pro Text", px, FontStyle.Regular);
            if (Has("Inter")) return Make("Inter", px, FontStyle.Regular);
            if (Has("Segoe UI Variable Text")) return Make("Segoe UI Variable Text", px, FontStyle.Regular);
            return Make("Segoe UI", px, FontStyle.Regular);
        }

        public static Font Semibold(float px, bool display)
        {
            if (Has("SF Pro Display") && display) return Make("SF Pro Display", px, FontStyle.Bold);
            if (Has("SF Pro Text")) return Make("SF Pro Text", px, FontStyle.Bold);
            if (Has("Inter SemiBold")) return Make("Inter SemiBold", px, FontStyle.Regular);
            if (Has("Inter")) return Make("Inter", px, FontStyle.Bold);
            if (display && Has("Segoe UI Variable Display Semib")) return Make("Segoe UI Variable Display Semib", px, FontStyle.Regular);
            if (Has("Segoe UI Variable Text Semibold")) return Make("Segoe UI Variable Text Semibold", px, FontStyle.Regular);
            return Make("Segoe UI Semibold", px, FontStyle.Regular);
        }
    }

    // ================================================================ sending without bringing the window forward
    // The Claude app exposes its message box ("Prompt") and its send button to Windows accessibility
    // (UI Automation). Setting the text and pressing the button through it works while the window stays
    // behind. Anything unexpected returns "fail" and the caller falls back to the visible way.
    static class BackgroundSend
    {
        static readonly Regex SendName = new Regex(@"^(send|enviar|submit|send message|enviar mensagem)$", RegexOptions.IgnoreCase);

        public static string Send(IntPtr hwnd, string text)
        {
            var root = System.Windows.Automation.AutomationElement.FromHandle(hwnd);
            System.Windows.Automation.AutomationElement edit = null;
            // Chromium builds its accessibility tree on the first request: ask again for a moment if needed
            for (int i = 0; i < 6 && edit == null; i++)
            {
                edit = root.FindFirst(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.AndCondition(
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Edit),
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "Prompt")));
                if (edit == null) Thread.Sleep(250);
            }
            if (edit == null) return "fail";
            object vpo;
            if (!edit.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out vpo)) return "fail";
            var vp = (System.Windows.Automation.ValuePattern)vpo;
            if (vp.Current.IsReadOnly) return "fail";
            if (vp.Current.Value.Trim().Length > 0) return "draft";   // never overwrite what you were typing

            vp.SetValue(text);
            Thread.Sleep(200);
            if (Norm(vp.Current.Value) != Norm(text)) { try { vp.SetValue(""); } catch { } return "fail"; }

            System.Windows.Automation.AutomationElement btn = null;
            for (int i = 0; i < 8 && btn == null; i++)
            {
                var all = root.FindAll(System.Windows.Automation.TreeScope.Descendants,
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button));
                foreach (System.Windows.Automation.AutomationElement b in all)
                {
                    try { if (b.Current.IsEnabled && SendName.IsMatch(b.Current.Name.Trim())) { btn = b; break; } } catch { }
                }
                if (btn == null) Thread.Sleep(150);
            }
            object ipo;
            if (btn == null || !btn.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out ipo))
            {
                try { vp.SetValue(""); } catch { }
                return "fail";
            }
            ((System.Windows.Automation.InvokePattern)ipo).Invoke();

            // sent = the message box empties
            for (int i = 0; i < 15; i++)
            {
                Thread.Sleep(100);
                try { if (vp.Current.Value.Trim().Length == 0) return "sent"; } catch { return "sent"; }
            }
            return "stuck";   // the text stays in the box; do not risk sending it twice
        }

        static string Norm(string s) { return Regex.Replace(s ?? "", @"\s+", " ").Trim(); }
    }

    // ================================================================ settings window
    class SettingsForm : Form
    {
        readonly Island isl;
        readonly float S;
        static readonly Color Bg = Color.FromArgb(24, 24, 27), Card = Color.FromArgb(36, 36, 40);
        static readonly Color Fg = Color.FromArgb(240, 240, 244), Dim = Color.FromArgb(150, 150, 160);
        static readonly Color Orange = Color.FromArgb(217, 119, 87), Violet = Color.FromArgb(124, 131, 255), Teal = Color.FromArgb(52, 190, 160), Green = Color.FromArgb(52, 199, 89);
        readonly Font fH1, fSec, fRow, fSub;
        readonly Panel body;
        Label usingLbl;
        int y;

        Config C { get { return isl.Cfg; } }
        int P(float v) { return (int)Math.Round(v * S); }

        public SettingsForm(Island island)
        {
            isl = island;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
            Text = L.T("Definições", "Settings") + " — PopAI";
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true;
            BackColor = Bg; ForeColor = Fg;
            ClientSize = new Size(P(460), P(640));
            try { Icon = Icon.ExtractAssociatedIcon(Startup.IconPath); } catch { }
            fH1 = Fonts.Semibold(P(20), true); fSec = Fonts.Semibold(P(11), false);
            fRow = Fonts.Regular(P(13)); fSub = Fonts.Regular(P(11));

            body = new Panel(); body.Dock = DockStyle.Fill; body.AutoScroll = true; body.BackColor = Bg;
            Controls.Add(body);
            Build();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1; try { N.DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }      // dark title bar
            int round = 2; try { N.DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { } // rounded corners (Windows 11)
        }

        // ------------------------------------------------------------ layout
        void Build()
        {
            body.SuspendLayout();
            int scroll = body.VerticalScroll.Value;
            body.AutoScrollPosition = new Point(0, 0);
            body.Controls.Clear();
            y = P(22);
            var h1 = Lbl(L.T("Definições", "Settings"), fH1, Fg); h1.Location = new Point(P(24), y); y += P(36);
            usingLbl = Lbl("", fSub, Dim); usingLbl.Location = new Point(P(24), y); y += P(28);
            UpdateUsing();

            Section(L.T("AGENTES", "AGENTS"));
            bool claudeHere = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"));
            AgentRow("Claude Code", Orange, claudeHere, C.AgentClaude, delegate (bool v) { C.AgentClaude = v; ApplyAgents(); });
            AgentRow("Antigravity", Violet, Antigravity.Installed(), C.AgentAntigravity, delegate (bool v) { C.AgentAntigravity = v; ApplyAgents(); });
            Toggle(L.T("Aprovar comandos do Antigravity aqui", "Approve Antigravity commands here"),
                L.T("Cada comando de terminal espera por Autorizar/Rejeitar.", "Every terminal command waits for Allow/Deny."),
                C.AntigravityApproveCommands, delegate (bool v) { C.AntigravityApproveCommands = v; ApplyAgents(); }, true);
            AgentRow("Codex", Teal, Codex.Installed(), C.AgentCodex, delegate (bool v) { C.AgentCodex = v; ApplyAgents(); });
            Note(L.T("As conversas que já estavam abertas só ficam ligadas depois de as reabrires.", "Conversations that were already open connect after you reopen them."));
            if (C.AgentCodex) Note(L.T("No Codex, confia nos hooks uma vez: /hooks no terminal ou Definições › Hooks na app.", "In Codex, trust the hooks once: /hooks in the terminal or Settings › Hooks in the app."));

            Section(L.T("NOTIFICAÇÕES", "NOTIFICATIONS"));
            Toggle(L.T("Terminou", "Finished"), null, C.NotifyDone, delegate (bool v) { C.NotifyDone = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Precisa de ti", "Needs you"), null, C.NotifyInput, delegate (bool v) { C.NotifyInput = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Pedidos de autorização", "Permission requests"), null, C.NotifyPermission, delegate (bool v) { C.NotifyPermission = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Erros", "Errors"), null, C.NotifyError, delegate (bool v) { C.NotifyError = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Não incomodar em ecrã inteiro", "Do not disturb in full screen"), L.T("Jogos, vídeos e apresentações.", "Games, videos and presentations."), C.QuietFullscreen, delegate (bool v) { C.QuietFullscreen = v; isl.ConfigChanged(); }, false);
            Choice(L.T("Volume do som", "Sound volume"), new[] { L.T("Sem som", "Mute"), "10%", "18%", "30%", "50%" }, new object[] { 0, 10, 18, 30, 50 },
                C.Sounds ? (object)C.SoundVolume : 0, delegate (object o) { int v = (int)o; C.SoundVolume = v; C.Sounds = v > 0; isl.ConfigChanged(); if (v > 0) Chime.Play(v, "done"); });

            Section(L.T("APARÊNCIA", "APPEARANCE"));
            Toggle(L.T("Mostrar a bola no ecrã", "Show the ball on screen"), null, C.ShowIsland, delegate (bool v) { C.ShowIsland = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Ícone junto ao relógio", "Icon next to the clock"), null, C.TrayIcon, delegate (bool v) { C.TrayIcon = v; isl.ConfigChanged(); }, false);
            Choice(L.T("Transparência", "Transparency"), new[] { L.T("Pouca", "Low"), L.T("Média", "Medium"), L.T("Muita", "High") }, new object[] { 82, 66, 50 },
                C.GlassTint, delegate (object o) { C.GlassTint = (int)o; isl.ConfigChanged(); });
            Choice(L.T("Símbolo do Claude", "Claude symbol"), new[] { L.T("Pílula", "Pill"), L.T("Estrela", "Spark") }, new object[] { "island", "spark" },
                C.Logo, delegate (object o) { C.Logo = (string)o; isl.ConfigChanged(); });
            Choice(L.T("Idioma", "Language"), new[] { L.T("Automático", "Automatic"), "Português", "English" }, new object[] { "auto", "pt", "en" },
                C.Language, delegate (object o) { C.Language = (string)o; isl.ConfigChanged(); Text = L.T("Definições", "Settings") + " — PopAI"; BeginInvoke((Action)Build); });

            Section(L.T("GERAL", "GENERAL"));
            Toggle(L.T("Iniciar com o Windows", "Start with Windows"), null, C.StartWithWindows, delegate (bool v) { C.StartWithWindows = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Manter o cartão aberto", "Keep the card open"), null, C.Pinned, delegate (bool v) { C.Pinned = v; isl.ConfigChanged(); }, false);
            Toggle(L.T("Enviar respostas automaticamente", "Send replies automatically"), L.T("Só quando a conversa certa está aberta no Claude.", "Only when the right conversation is open in Claude."), C.AutoSend, delegate (bool v) { C.AutoSend = v; isl.ConfigChanged(); }, false);

            y += P(14);
            var adv = LinkBtn(L.T("Ficheiro de configuração avançado", "Advanced configuration file"), Dim);
            adv.Location = new Point(P(24), y);
            adv.Click += delegate { try { Process.Start("notepad.exe", "\"" + Config.FilePath + "\""); } catch { } };
            var un = LinkBtn(L.T("Desinstalar…", "Uninstall…"), Color.FromArgb(255, 105, 97));
            un.Location = new Point(P(436) - un.PreferredSize.Width, y);
            un.Click += delegate { Close(); isl.RequestUninstall(); };
            y += P(40);
            var pad = new Panel(); pad.Location = new Point(0, y); pad.Size = new Size(1, P(4)); body.Controls.Add(pad);
            body.ResumeLayout();
            body.AutoScrollPosition = new Point(0, scroll);
        }

        void UpdateUsing()
        {
            var on = new List<string>();
            if (C.AgentClaude) on.Add("Claude Code");
            if (C.AgentAntigravity) on.Add("Antigravity");
            if (C.AgentCodex) on.Add("Codex");
            usingLbl.Text = on.Count == 0 ? L.T("Nenhum agente ligado.", "No agent connected.") : L.T("A usar: ", "Using: ") + string.Join("  ·  ", on.ToArray());
        }

        void ApplyAgents()
        {
            isl.ConfigChanged();
            try { Installer.ApplyAgents(C); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "PopAI", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            UpdateUsing();
            BeginInvoke((Action)Build);   // agent notes depend on what is on
        }

        // ------------------------------------------------------------ building blocks
        Label Lbl(string t, Font f, Color c)
        {
            var l = new Label(); l.Text = t; l.Font = f; l.ForeColor = c; l.BackColor = Color.Transparent; l.AutoSize = true;
            body.Controls.Add(l); return l;
        }

        Label LinkBtn(string t, Color c)
        {
            var l = Lbl(t, fSub, c); l.Cursor = Cursors.Hand;
            var under = new Font(fSub, FontStyle.Underline);
            l.MouseEnter += delegate { l.Font = under; };
            l.MouseLeave += delegate { l.Font = fSub; };
            return l;
        }

        void Section(string t)
        {
            y += P(10);
            var l = Lbl(t, fSec, Dim); l.Location = new Point(P(26), y);
            y += P(24);
        }

        void Note(string t)
        {
            var l = Lbl(t, fSub, Dim); l.AutoSize = false; l.Size = new Size(P(400), P(32)); l.Location = new Point(P(28), y);
            y += P(36);
        }

        Panel Row(int h)
        {
            var p = new RowPanel(); p.BackColor = Card; p.Location = new Point(P(20), y); p.Size = new Size(P(420), h);
            body.Controls.Add(p); y += h + P(6);
            return p;
        }

        Label RowText(Panel p, string t, Font f, Color c, int x, int yy)
        {
            var l = new Label(); l.Text = t; l.Font = f; l.ForeColor = c; l.AutoSize = true; l.BackColor = Card;
            l.Location = new Point(x, yy); p.Controls.Add(l); return l;
        }

        void Toggle(string title, string sub, bool value, Action<bool> set, bool indent)
        {
            var p = Row(sub == null ? P(44) : P(58));
            int x = indent ? P(30) : P(16);
            RowText(p, title, fRow, Fg, x, sub == null ? P(12) : P(9));
            if (sub != null) RowText(p, sub, fSub, Dim, x, P(32));
            var sw = new Switch(S, Card); sw.On = value; sw.Location = new Point(p.Width - P(58), (p.Height - P(24)) / 2);
            sw.Changed += delegate { set(sw.On); };
            p.Controls.Add(sw);
        }

        void AgentRow(string name, Color accent, bool installed, bool value, Action<bool> set)
        {
            var p = Row(P(58));
            var dot = new Dot(accent, Card); dot.Location = new Point(P(16), P(21)); dot.Size = new Size(P(14), P(14)); p.Controls.Add(dot);
            RowText(p, name, fRow, Fg, P(40), P(9));
            RowText(p, installed ? L.T("Encontrado neste PC", "Found on this PC") : L.T("Não encontrado neste PC", "Not found on this PC"),
                fSub, installed ? Green : Dim, P(40), P(32));
            var sw = new Switch(S, Card); sw.On = value; sw.Accent = accent; sw.Location = new Point(p.Width - P(58), P(17));
            sw.Changed += delegate { set(sw.On); };
            p.Controls.Add(sw);
        }

        void Choice(string title, string[] labels, object[] values, object current, Action<object> set)
        {
            var p = Row(P(78));
            RowText(p, title, fRow, Fg, P(16), P(10));
            int idx = 0;
            for (int i = 0; i < values.Length; i++) if (values[i].Equals(current)) idx = i;
            var seg = new Segmented(S, labels, fSub, Card); seg.Index = idx;
            seg.Location = new Point(P(14), P(38)); seg.Size = new Size(p.Width - P(28), P(30));
            seg.Changed += delegate { set(values[seg.Index]); };
            p.Controls.Add(seg);
        }

        // ------------------------------------------------------------ controls
        class RowPanel : Panel
        {
            public RowPanel() { DoubleBuffered = true; }
            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                int r = Math.Max(8, Math.Min(14, Height / 4));
                using (var gp = new GraphicsPath())
                {
                    gp.AddArc(0, 0, r * 2, r * 2, 180, 90); gp.AddArc(Width - r * 2, 0, r * 2, r * 2, 270, 90);
                    gp.AddArc(Width - r * 2, Height - r * 2, r * 2, r * 2, 0, 90); gp.AddArc(0, Height - r * 2, r * 2, r * 2, 90, 90);
                    gp.CloseFigure();
                    Region = new Region(gp);
                }
            }
        }

        class Dot : Control
        {
            readonly Color c;
            public Dot(Color c, Color bg) { this.c = c; DoubleBuffered = true; BackColor = bg; }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(c)) e.Graphics.FillEllipse(b, 1, 1, Width - 3, Height - 3);
            }
        }

        class Switch : Control
        {
            public bool On; public Color Accent = Color.FromArgb(52, 199, 89);
            public event EventHandler Changed;
            float t = -1;   // 0 off .. 1 on (animated)
            readonly System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer();
            public Switch(float s, Color bg)
            {
                DoubleBuffered = true; BackColor = bg;
                Size = new Size((int)(44 * s), (int)(24 * s)); Cursor = Cursors.Hand;
                tm.Interval = 15;
                tm.Tick += delegate
                {
                    float goal = On ? 1 : 0; t += (goal - t) * 0.35f;
                    if (Math.Abs(goal - t) < 0.01f) { t = goal; tm.Stop(); }
                    Invalidate();
                };
            }
            protected override void Dispose(bool disposing) { if (disposing) tm.Dispose(); base.Dispose(disposing); }
            protected override void OnClick(EventArgs e) { On = !On; tm.Start(); if (Changed != null) Changed(this, EventArgs.Empty); }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (t < 0) t = On ? 1 : 0;
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                float w = Width - 1, h = Height - 1;
                Color off = Color.FromArgb(72, 72, 80);
                Color c = Color.FromArgb((int)(off.R + (Accent.R - off.R) * t), (int)(off.G + (Accent.G - off.G) * t), (int)(off.B + (Accent.B - off.B) * t));
                using (var gp = new GraphicsPath())
                {
                    gp.AddArc(0, 0, h, h, 90, 180); gp.AddArc(w - h, 0, h, h, 270, 180); gp.CloseFigure();
                    using (var b = new SolidBrush(c)) g.FillPath(b, gp);
                }
                float d = h - 4, x = 2 + (w - h) * t;
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, 2, d, d);
            }
        }

        class Segmented : Control
        {
            readonly string[] items; readonly Font f; readonly float s;
            public int Index; public event EventHandler Changed;
            public Segmented(float s, string[] items, Font f, Color bg)
            {
                this.s = s; this.items = items; this.f = f;
                DoubleBuffered = true; BackColor = bg; Cursor = Cursors.Hand;
            }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                int i = Math.Max(0, Math.Min(items.Length - 1, e.X * items.Length / Math.Max(1, Width)));
                if (i != Index) { Index = i; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
            }
            static GraphicsPath Pill(RectangleF r, float rad)
            {
                var gp = new GraphicsPath(); float d = rad * 2;
                gp.AddArc(r.X, r.Y, d, d, 180, 90); gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                gp.CloseFigure(); return gp;
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                var all = new RectangleF(0, 0, Width - 1, Height - 1);
                using (var gp = Pill(all, 7 * s)) using (var b = new SolidBrush(Color.FromArgb(24, 24, 27))) g.FillPath(b, gp);
                float w = all.Width / items.Length;
                var sel = new RectangleF(w * Index + 2, 2, w - 4, all.Height - 4);
                using (var gp = Pill(sel, 6 * s)) using (var b = new SolidBrush(Color.FromArgb(70, 70, 78))) g.FillPath(b, gp);
                using (var sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    for (int i = 0; i < items.Length; i++)
                        using (var b = new SolidBrush(i == Index ? Color.White : Color.FromArgb(170, 170, 180)))
                            g.DrawString(items[i], f, b, new RectangleF(w * i, 0, w, all.Height), sf);
                }
            }
        }
    }

    // ================================================================ sound: short, soft, original two-note chime
    static class Chime
    {
        public static void Play(int volume, string kind)
        {
            try
            {
                byte[] wav = Build(Math.Max(0, Math.Min(100, volume)) / 100f, kind);
                var p = new System.Media.SoundPlayer(new MemoryStream(wav));
                p.Play();
            }
            catch (Exception ex) { U.Log("sound: " + ex.Message); }
        }

        static byte[] Build(float vol, string kind)
        {
            const int rate = 44100;
            // notes (Hz, start s): attention = rising fifth, done = soft falling third, error = low pair
            double[][] notes = kind == "attention" ? new[] { new[] { 880.0, 0.0 }, new[] { 1318.5, 0.11 } }
                             : kind == "error" ? new[] { new[] { 523.3, 0.0 }, new[] { 466.2, 0.12 } }
                             : new[] { new[] { 1174.7, 0.0 }, new[] { 987.8, 0.10 } };
            double len = 0.62;
            int n = (int)(rate * len);
            var samples = new float[n];
            foreach (var note in notes)
            {
                double f = note[0]; int start = (int)(note[1] * rate);
                for (int i = start; i < n; i++)
                {
                    double t = (i - start) / (double)rate;
                    double env = Math.Min(1, t / 0.006) * Math.Exp(-t * 7.5);   // quick attack, glassy decay
                    double v = Math.Sin(2 * Math.PI * f * t) + 0.22 * Math.Sin(2 * Math.PI * f * 2 * t) * Math.Exp(-t * 14)
                             + 0.08 * Math.Sin(2 * Math.PI * f * 3.01 * t) * Math.Exp(-t * 20);
                    samples[i] += (float)(v * env * 0.42);
                }
            }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                for (int i = 0; i < n; i++)
                {
                    float fade = i > n - 800 ? (n - i) / 800f : 1f;
                    float x = Math.Max(-1f, Math.Min(1f, samples[i] * vol * fade));
                    w.Write((short)(x * 32000));
                }
                w.Flush();
                return ms.ToArray();
            }
        }
    }

    // ================================================================ installer (hooks in ~/.claude/settings.json)
    public static class Installer
    {
        public static string Install(string baseDir)
        {
            Program.BaseDir = baseDir;
            bool fresh = !File.Exists(Config.FilePath);
            var cfg = Config.Load();
            if (fresh)
            {
                // first install: preselect the agents found on this PC and open the settings window to confirm
                cfg.AgentAntigravity = Antigravity.Installed();
                cfg.AgentCodex = Codex.Installed();
                cfg.ShowSettingsOnStart = true;
                cfg.Save();
            }
            ApplyAgents(cfg);
            Startup.WriteIcon(Startup.IconPath);
            Startup.Apply(cfg.StartWithWindows);
            Startup.Make(Startup.DesktopLink, "-Show");
            Startup.Make(Startup.StartMenuLink, "-Show");   // findable by typing the name in Windows search
            Startup.RemoveOldLinks();
            return SettingsPath;
        }

        public static void ApplyAgents(Config cfg)
        {
            try { SetClaude(cfg.AgentClaude, cfg); } catch (Exception ex) { U.Log("claude hooks: " + ex.Message); }
            try { SetAntigravity(cfg.AgentAntigravity, cfg); } catch (Exception ex) { U.Log("antigravity hooks: " + ex.Message); }
            try { SetCodex(cfg.AgentCodex, cfg); } catch (Exception ex) { U.Log("codex hooks: " + ex.Message); }
        }

        // ---------------------------------------------------------------- Claude Code: ~/.claude/settings.json
        public static void SetClaude(bool on, Config cfg)
        {
            string sp = SettingsPath;
            var js = U.Js();
            Dictionary<string, object> root = new Dictionary<string, object>();
            if (File.Exists(sp))
            {
                string bak = sp + ".bak-notifier-cs";
                if (!File.Exists(bak)) File.Copy(sp, bak);
                root = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(sp, Encoding.UTF8)) ?? root;
            }
            else if (!on) return;
            var hooks = U.Obj(root, "hooks");
            if (hooks == null) { hooks = new Dictionary<string, object>(); root["hooks"] = hooks; }

            RemoveOurs(hooks, cfg);
            if (on)
            {
                var launch = new Dictionary<string, object>();
                launch["type"] = "command";
                launch["command"] = LauncherCommand();
                launch["async"] = true;
                launch["timeout"] = 30;
                Add(hooks, "SessionStart", null, launch);
                Add(hooks, "SessionStart", null, Http(cfg, "start", 5));
                Add(hooks, "UserPromptSubmit", null, Http(cfg, "prompt", 5));
                Add(hooks, "PreToolUse", "AskUserQuestion|ExitPlanMode", Http(cfg, "ask", 5));
                Add(hooks, "PreToolUse", "*", Http(cfg, "pre", 3));
                Add(hooks, "PermissionRequest", "*", Http(cfg, "permission", cfg.PermissionTimeoutSec + 15));
                Add(hooks, "PostToolUse", "*", Http(cfg, "tool", 5));
                Add(hooks, "PostToolUseFailure", "*", Http(cfg, "tool", 5));
                Add(hooks, "Notification", null, Http(cfg, "notify", 5));
                Add(hooks, "Stop", null, Http(cfg, "stop", 10));
                Add(hooks, "StopFailure", null, Http(cfg, "stopfail", 5));
                Add(hooks, "SessionEnd", null, Http(cfg, "end", 5));
            }
            if (hooks.Count == 0) root.Remove("hooks");
            File.WriteAllText(sp, U.Pretty(root), new UTF8Encoding(false));
        }

        static string LauncherCommand()
        {
            string bd = Program.BaseDir.Replace('\\', '/');
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe").Replace('\\', '/');
            return "\"" + ps + "\" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + bd + "/PopAI.ps1\"";
        }

        // ---------------------------------------------------------------- Antigravity: ~/.gemini/config/hooks.json
        // Antigravity hooks are commands run by cmd.exe with the event JSON on stdin; curl (part of Windows)
        // forwards it to the notifier and prints the answer (the PreToolUse decision) on stdout.
        public static string AntigravityHooksPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @".gemini\config\hooks.json"); }
        }
        const string AgKey = "popai";
        static readonly string[] OldAgKeys = { "claude-notifier", "code-notifitek", "popa" };

        public static void SetAntigravity(bool on, Config cfg)
        {
            string hp = AntigravityHooksPath;
            var root = new Dictionary<string, object>();
            if (File.Exists(hp))
            {
                string bak = hp + ".bak-notifier";
                if (!File.Exists(bak)) File.Copy(hp, bak);
                string txt = File.ReadAllText(hp, Encoding.UTF8);
                if (txt.Trim().Length > 0)
                    root = U.Js().Deserialize<Dictionary<string, object>>(txt);   // throws on a broken file: then we leave it alone
                if (root == null) root = new Dictionary<string, object>();
            }
            else if (!on) return;
            root.Remove(AgKey); foreach (var k in OldAgKeys) root.Remove(k);
            if (on)
            {
                var def = new Dictionary<string, object>();
                def["SessionStart"] = new ArrayList { Cmd(AgLauncher(), 20), Cmd(Curl(cfg, "ag-start", 5), 8) };
                def["PreInvocation"] = new ArrayList { Cmd(Curl(cfg, "ag-preinv", 5), 8) };
                def["PreToolUse"] = new ArrayList { Group(Cmd(Curl(cfg, "ag-pre", cfg.PermissionTimeoutSec + 10), cfg.PermissionTimeoutSec + 15)) };
                def["PostToolUse"] = new ArrayList { Group(Cmd(Curl(cfg, "ag-post", 5), 8)) };
                def["Stop"] = new ArrayList { Cmd(Curl(cfg, "ag-stop", 8), 12) };
                root[AgKey] = def;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(hp));
            File.WriteAllText(hp, U.Pretty(root), new UTF8Encoding(false));
        }

        static Dictionary<string, object> Cmd(string command, int timeout)
        {
            var h = new Dictionary<string, object>();
            h["type"] = "command"; h["command"] = command; h["timeout"] = timeout;
            return h;
        }

        static Dictionary<string, object> Group(Dictionary<string, object> hook)
        {
            var g = new Dictionary<string, object>();
            g["matcher"] = "*"; g["hooks"] = new ArrayList { hook };
            return g;
        }

        // ---------------------------------------------------------------- Codex: %CODEX_HOME%\hooks.json (default ~/.codex)
        // Same event names and payloads as Claude Code; commands only (no http hooks), so curl forwards stdin.
        // Codex runs a new or changed hook only after the user trusts it (/hooks in the CLI, Settings > Hooks in the app).
        public static string CodexHooksPath
        {
            get
            {
                string home = Environment.GetEnvironmentVariable("CODEX_HOME");
                if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
                return Path.Combine(home, "hooks.json");
            }
        }

        public static void SetCodex(bool on, Config cfg)
        {
            string hp = CodexHooksPath;
            var root = new Dictionary<string, object>();
            if (File.Exists(hp))
            {
                string bak = hp + ".bak-notifier";
                if (!File.Exists(bak)) File.Copy(hp, bak);
                string txt = File.ReadAllText(hp, Encoding.UTF8);
                if (txt.Trim().Length > 0) root = U.Js().Deserialize<Dictionary<string, object>>(txt);
                if (root == null) root = new Dictionary<string, object>();
            }
            else if (!on) return;
            var hooks = U.Obj(root, "hooks");
            if (hooks == null) { hooks = new Dictionary<string, object>(); root["hooks"] = hooks; }
            RemoveOurs(hooks, cfg);
            if (on)
            {
                var launch = Cmd(CxLauncher(), 30); launch["async"] = true;
                Add(hooks, "SessionStart", null, launch);
                Add(hooks, "SessionStart", null, Cmd(CxCurl(cfg, "start", 5), 8));
                Add(hooks, "UserPromptSubmit", null, Cmd(CxCurl(cfg, "prompt", 5), 8));
                Add(hooks, "PreToolUse", "*", Cmd(CxCurl(cfg, "pre", 3), 5));
                Add(hooks, "PermissionRequest", "*", Cmd(CxCurl(cfg, "permission", cfg.PermissionTimeoutSec + 10), cfg.PermissionTimeoutSec + 15));
                Add(hooks, "PostToolUse", "*", Cmd(CxCurl(cfg, "tool", 5), 8));
                Add(hooks, "Stop", null, Cmd(CxCurl(cfg, "stop", 8), 12));
                var end = Cmd(CxCurl(cfg, "end", 2), 3); end["async"] = true;
                Add(hooks, "SessionEnd", null, end);
            }
            if (hooks.Count == 0) root.Remove("hooks");
            if (root.Count == 0 && !on) { try { File.Delete(hp); } catch { } return; }
            Directory.CreateDirectory(Path.GetDirectoryName(hp));
            File.WriteAllText(hp, U.Pretty(root), new UTF8Encoding(false));
        }

        // Codex does not document which shell runs hooks on Windows, so the command holds only plain words:
        // the curl options with shell-special characters ("@-") live in a small curl config file.
        static string CurlRc
        {
            get
            {
                string f = Path.Combine(Config.Dir, "hook.curlrc");
                string body = "header = \"Content-Type: application/json\"\ndata-binary = \"@-\"\nsilent\n";
                try { if (!File.Exists(f) || File.ReadAllText(f) != body) { Directory.CreateDirectory(Config.Dir); File.WriteAllText(f, body, new UTF8Encoding(false)); } } catch { }
                return f;
            }
        }

        static string CxCurl(Config c, string evt, int maxSec)
        {
            string curl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
            if (curl.IndexOf(' ') >= 0) curl = "curl.exe";
            return curl.Replace('\\', '/') + " -m " + maxSec + " -K " + Q(CurlRc.Replace('\\', '/')) + " http://127.0.0.1:" + c.Port + "/hook/cx-" + evt + "?k=" + c.Token;
        }

        static string CxLauncher()
        {
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (ps.IndexOf(' ') >= 0) ps = "powershell.exe";
            return ps.Replace('\\', '/') + " -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + Q(Path.Combine(Program.BaseDir, "PopAI.ps1").Replace('\\', '/'));
        }

        // cmd.exe /c drops the first and last quote when a command starts with one, so these never start with a quote
        static string Q(string path) { return path.IndexOf(' ') >= 0 ? "\"" + path + "\"" : path; }

        static string Curl(Config c, string evt, int maxSec)
        {
            string curl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "curl.exe");
            if (curl.IndexOf(' ') >= 0) curl = "curl.exe";
            return curl + " -s -m " + maxSec + " -H \"Content-Type: application/json\" --data-binary @- http://127.0.0.1:" + c.Port + "/hook/" + evt + "?k=" + c.Token;
        }

        static string AgLauncher()
        {
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (ps.IndexOf(' ') >= 0) ps = "powershell.exe";
            // prints {} so Antigravity reads a valid (empty) answer
            return ps + " -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " + Q(Path.Combine(Program.BaseDir, "PopAI.ps1")) + " & echo {}";
        }

        static void RemoveOurs(Dictionary<string, object> hooks, Config cfg)
        {
            string marker = ":" + cfg.Port + "/hook/";
            foreach (var ev in new List<string>(hooks.Keys))
            {
                var groups = hooks[ev] as ArrayList;
                if (groups == null) continue;
                for (int i = groups.Count - 1; i >= 0; i--)
                {
                    var gr = groups[i] as Dictionary<string, object>;
                    var hs = gr == null || !gr.ContainsKey("hooks") ? null : gr["hooks"] as ArrayList;
                    if (hs == null) continue;
                    for (int j = hs.Count - 1; j >= 0; j--)
                    {
                        var h = hs[j] as Dictionary<string, object>;
                        string t = (U.Str(h, "command") + " " + U.Str(h, "url")).ToLowerInvariant();
                        if (t.Contains("notifier") || t.Contains("notifitek") || t.Contains("popa") || t.Contains(marker)) hs.RemoveAt(j);
                    }
                    if (hs.Count == 0) groups.RemoveAt(i);
                }
                if (groups.Count == 0) hooks.Remove(ev);
            }
        }

        static string SettingsPath { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"), "settings.json"); } }

        public static void Uninstall()
        {
            var cfg = Config.Load();
            try { SetClaude(false, cfg); } catch (Exception ex) { U.Log("uninstall claude: " + ex.Message); }
            try { SetAntigravity(false, cfg); } catch (Exception ex) { U.Log("uninstall antigravity: " + ex.Message); }
            try { SetCodex(false, cfg); } catch (Exception ex) { U.Log("uninstall codex: " + ex.Message); }
            Startup.Apply(false);
            try { if (File.Exists(Startup.DesktopLink)) File.Delete(Startup.DesktopLink); } catch { }
            Startup.RemoveOldLinks();
            try { if (File.Exists(Startup.StartMenuLink)) File.Delete(Startup.StartMenuLink); } catch { }
        }

        static Dictionary<string, object> Http(Config c, string evt, int timeout)
        {
            var h = new Dictionary<string, object>();
            h["type"] = "http";
            h["url"] = "http://127.0.0.1:" + c.Port + "/hook/" + evt + "?k=" + c.Token;
            h["timeout"] = timeout;
            return h;
        }

        static void Add(Dictionary<string, object> hooks, string ev, string matcher, Dictionary<string, object> hook)
        {
            ArrayList groups = hooks.ContainsKey(ev) ? hooks[ev] as ArrayList : null;
            if (groups == null) { groups = new ArrayList(); hooks[ev] = groups; }
            var gr = new Dictionary<string, object>();
            if (matcher != null) gr["matcher"] = matcher;
            gr["hooks"] = new ArrayList { hook };
            groups.Add(gr);
        }
    }

    // ================================================================ entry
    public static class Program
    {
        public const string MutexName = "Local\\PopAIGui";
        public static string BaseDir = "";
        static Mutex mutex;

        public static void Run(string baseDir)
        {
            BaseDir = baseDir;
            bool created;
            mutex = new Mutex(true, MutexName, out created);
            if (!created) return;
            try { N.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { try { N.SetProcessDPIAware(); } catch { } }
            try { Application.EnableVisualStyles(); } catch { }
            try { Application.SetCompatibleTextRenderingDefault(false); } catch { }
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { U.Log("ui: " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { U.Log("fatal: " + e.ExceptionObject); };
            try { Application.Run(new Island()); }
            catch (Exception ex) { U.Log("run: " + ex); }
            GC.KeepAlive(mutex);
        }
    }
}
