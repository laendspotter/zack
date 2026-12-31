// zackctl: die kommandozeile für ai-agenten. schickt eine zeile json an das laufende zack, druckt die antwort
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

static partial class ZackCtl
{
    const string Help = @"zackctl - steuert das laufende zack. antwort ist immer eine zeile json.

status in der insel
  zackctl status ""tests laufen"" [--p 40 | --schritt 2/5]   zwischenstand mit progressbalken
  zackctl fertig ""build ist durch""                         fertig-meldung mit ton
  zackctl frage ""darf ich pushen?""                         du wartest auf den user
  zackctl frage ""welche farbe?"" --wahl ""rot,blau""          buttons in der insel (max 4), wartet auf den klick
          [--warten 300]                                   antwort: {""ok"":true,""antwort"":""blau""}
  zackctl hooks                                            config, damit claude code sich von selbst meldet
  zackctl mcp [--wer gpt]                                  mcp-server (stdio) für codex, chatgpt & co
  ein ""zuruf"" in der antwort ist eine nachricht vom user, ""stopp"":true heißt: aufhören und warten
  zackctl weg [--alle]                                     eigenen eintrag (oder alle) entfernen
  --info ""was grad sache ist""  zweite zeile unter dem balken (bei jeder meldung neu mitgeben)
  optionen: --wer claude|gpt|name   --id x (mehrere aufgaben gleichzeitig)

pc
  zackctl info                  bildschirme, maus, was wo liegt
  zackctl fenster               offene fenster mit position
  zackctl apps [suche]          installierte apps
  zackctl oeffnen ""name""        app starten (nur bei eindeutigem treffer)
  zackctl musik toggle|next|prev
  zackctl erinnere ""in 10 min pizza""   erinnerung anlegen, ohne zeit landet es in der notiz
  zackctl intro                 ladescreen-vorschau
  zackctl pfad                  user zeichnet den weg fürs intro
  zackctl demo                  show zum abfilmen (esc stoppt)

exit: 0 ok, 1 fehler, 2 zack läuft nicht";

    static int Main(string[] argv)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (argv.Length == 0 || argv[0] == "hilfe" || argv[0] == "--help" || argv[0] == "-h" || argv[0] == "/?")
        {
            Console.WriteLine(Help);
            return 0;
        }

        if (argv[0] == "hook") return Hook(Option(argv, "--wer", "claude"));
        if (argv[0] == "mcp") return Mcp(Option(argv, "--wer", "gpt"));
        if (argv[0] == "hooks") { Console.WriteLine(HookConfig()); return 0; }

        int wait = 300;
        var send = new Dictionary<string, string> { { "cmd", argv[0].ToLowerInvariant() } };
        var words = new List<string>();
        for (int i = 1; i < argv.Length; i++)
        {
            var a = argv[i];
            if (a == "--alle") send["alle"] = "1";
            else if (a == "--wahl" && i + 1 < argv.Length) send["wahl"] = argv[++i];
            else if (a == "--warten" && i + 1 < argv.Length) { if (!int.TryParse(argv[++i], out wait) || wait < 1) return Out("--warten will sekunden"); }
            else if ((a == "--p" || a == "--wer" || a == "--id" || a == "--info") && i + 1 < argv.Length) send[a.Substring(2)] = a == "--p" ? argv[++i].TrimEnd('%') : argv[++i];
            else if (a == "--schritt" && i + 1 < argv.Length)
            {
                var parts = argv[++i].Split('/');
                int n, of;
                if (parts.Length != 2 || !int.TryParse(parts[0], out n) || !int.TryParse(parts[1], out of) || of < 1) return Out("--schritt will sowas wie 2/5");
                // schritt 2 läuft grad = einer ist fertig
                send["p"] = (100 * Math.Max(0, Math.Min(n - 1, of)) / of).ToString();
            }
            else if (a.StartsWith("--")) return Out("unbekannte option: " + a);
            else words.Add(a);
        }
        send["text"] = string.Join(" ", words.ToArray());
        // claude code setzt CLAUDECODE, dann muss man --wer nicht angeben
        if (!send.ContainsKey("wer")) send["wer"] = Environment.GetEnvironmentVariable("CLAUDECODE") != null ? "claude" : "ai";
        if (!send.ContainsKey("id")) send["id"] = Environment.GetEnvironmentVariable("CLAUDE_CODE_SESSION_ID") ?? "";

        try
        {
            var answer = Send(send, 2000);
            if (send["cmd"] == "frage" && send.ContainsKey("wahl")) answer = WaitForClick(send, answer, wait);
            Console.WriteLine(answer);
            return answer.Contains("\"ok\":true") ? 0 : 1;
        }
        catch (TimeoutException) { Out("zack läuft nicht (oder ist eine alte version)"); return 2; }
        catch (Exception ex) { return Out(ex.Message); }
    }

    static string Send(Dictionary<string, string> send, int timeout)
    {
        using (var pipe = new NamedPipeClientStream(".", "zack-ai-" + Process.GetCurrentProcess().SessionId, PipeDirection.InOut))
        {
            pipe.Connect(timeout);
            var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(send) + "\n");
            pipe.Write(bytes, 0, bytes.Length);
            return new StreamReader(pipe, new UTF8Encoding(false)).ReadLine() ?? "";
        }
    }

    // zack soll nicht blockieren, also fragt zackctl selber nach, bis geklickt wurde
    static string WaitForClick(Dictionary<string, string> send, string first, int seconds)
    {
        var json = new JavaScriptSerializer();
        var reply = json.Deserialize<Dictionary<string, object>>(first);
        if (!reply.ContainsKey("frage")) return first;
        var poll = new Dictionary<string, string> { { "cmd", "antwort" }, { "wer", send["wer"] }, { "id", send["id"] }, { "frage", reply["frage"].ToString() } };
        var until = DateTime.Now.AddSeconds(seconds);
        while (DateTime.Now < until)
        {
            Thread.Sleep(300);
            var answer = Send(poll, 2000);
            if (answer.Contains("\"antwort\"") || !answer.Contains("\"ok\":true")) return answer;
        }
        return json.Serialize(new Dictionary<string, object> { { "ok", false }, { "fehler", "keine antwort, frag im chat" } });
    }

    // ---------- claude code hooks ----------

    static string Option(string[] argv, string name, string fallback)
    {
        int i = Array.IndexOf(argv, name);
        return i >= 0 && i + 1 < argv.Length ? argv[i + 1] : fallback;
    }

    // liest das ereignis von claude code oder codex und macht daraus eine meldung. zuruf und stopp gehen
    // als antwort zurück. geht was schief: nix ausgeben und 0, damit die ai nie gestört wird
    static int Hook(string who)
    {
        try
        {
            var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)).ReadToEnd();
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var e = json.Deserialize<Dictionary<string, object>>(input);
            var name = Field(e, "hook_event_name");
            var tool = Field(e, "tool_name");
            var args = e.ContainsKey("tool_input") ? e["tool_input"] as Dictionary<string, object> : null;
            bool ours = Field(args, "command").Contains("zackctl") || tool.StartsWith("mcp__zack__"); // die ai meldet grad selber
            var send = new Dictionary<string, string> { { "cmd", "status" }, { "text", "arbeitet dran" }, { "wer", who }, { "id", Field(e, "session_id") }, { "auto", "1" } };
            switch (name)
            {
                case "UserPromptSubmit":
                    send["start"] = "1"; send["will"] = "1";
                    send["cwd"] = Field(e, "cwd");
                    var prompt = Field(e, "prompt");
                    send["prompt"] = prompt.Length > 1500 ? prompt.Substring(0, 1500) : prompt;
                    break;
                case "PreToolUse":
                    send["will"] = "1";
                    if (ours) send["cmd"] = "ping"; else send["info"] = Doing(tool, args);
                    var files = Edits(tool, args, Field(e, "cwd"));
                    if (files != "") send["datei"] = files;
                    break;
                case "PostToolUse":
                    send["will"] = "1";
                    if (ours) send["cmd"] = "ping";
                    else if (tool == "AskUserQuestion") send["start"] = "1"; // beantwortet
                    break;
                case "PermissionRequest":
                    send["cmd"] = "frage"; send["text"] = "braucht dein ok"; send["info"] = Doing(tool, args);
                    break;
                case "Notification":
                    if (Field(e, "notification_type") == "idle_prompt") return 0;
                    send["cmd"] = "frage"; send["text"] = "braucht dich kurz"; send["info"] = Field(e, "message");
                    break;
                case "Stop": send["cmd"] = "fertig"; send["text"] = "fertig"; send["will"] = "1"; break;
                case "SessionEnd": send["cmd"] = "weg"; break;
                default: return 0;
            }
            var reply = json.Deserialize<Dictionary<string, object>>(Send(send, 500));
            var output = Say(name, reply.ContainsKey("stopp"), Field(reply, "sperre"), Field(reply, "zuruf"));
            if (output != null) Console.WriteLine(json.Serialize(output));
        }
        catch { } // zack aus oder komisches json: egal
        return 0;
    }

    // welche dateien will dieser aufruf ändern? claude: file_path, codex: die zeilen im patch
    static string Edits(string tool, Dictionary<string, object> args, string cwd)
    {
        var paths = new List<string>();
        if (tool == "Edit" || tool == "Write" || tool == "NotebookEdit")
            paths.Add(Field(args, tool == "NotebookEdit" ? "notebook_path" : "file_path"));
        else if (tool == "apply_patch")
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(Field(args, "command"), @"^\*\*\* (?:(?:Update|Add|Delete) File|Move to): (.+?)\r?$", System.Text.RegularExpressions.RegexOptions.Multiline))
                paths.Add(m.Groups[1].Value);
        var full = new List<string>();
        foreach (var p in paths)
        {
            try { if (p != "" && full.Count < 20) full.Add(System.IO.Path.GetFullPath(System.IO.Path.Combine(cwd, p))); }
            catch { } // komischer pfad: dann ohne ampel
        }
        return string.Join("\n", full.ToArray());
    }

    static object Say(string name, bool stop, string blocked, string note)
    {
        var inner = new Dictionary<string, object> { { "hookEventName", name } };
        if (stop && name == "PreToolUse")
        {
            inner["permissionDecision"] = "deny";
            inner["permissionDecisionReason"] = "der user hat in zack auf stopp gedrückt. starte keine weiteren tools, sag kurz wo du stehst und warte auf ihn.";
        }
        else if (blocked != "" && name == "PreToolUse")
        {
            inner["permissionDecision"] = "deny";
            inner["permissionDecisionReason"] = blocked;
        }
        else if (note == "") return null;
        else
        {
            var message = "zuruf vom user über die zack-insel: " + note;
            if (name == "Stop") return new Dictionary<string, object> { { "decision", "block" }, { "reason", message } };
            inner["additionalContext"] = message;
        }
        return new Dictionary<string, object> { { "hookSpecificOutput", inner } };
    }

    static string Field(Dictionary<string, object> d, string key)
    {
        object v;
        return d != null && d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
    }

    static string Doing(string tool, Dictionary<string, object> args)
    {
        var file = Field(args, "file_path");
        if (file != "") file = System.IO.Path.GetFileName(file);
        switch (tool)
        {
            case "Bash":
            case "PowerShell": var what = Field(args, "description"); return what != "" ? what : "befehl läuft";
            case "Edit":
            case "Write": return "ändert " + file;
            case "apply_patch": return "ändert code";
            case "Read": return "liest " + file;
            case "Grep":
            case "Glob": return "sucht im code";
            case "WebSearch":
            case "WebFetch": return "sucht im web";
            case "Agent": return "subagent läuft";
            case "AskUserQuestion": return "hat eine frage";
            default: return tool.StartsWith("mcp__") ? "nutzt " + tool.Split(new[] { "__" }, StringSplitOptions.None)[tool.Split(new[] { "__" }, StringSplitOptions.None).Length - 1] : tool;
        }
    }

    static string HookConfig()
    {
        var exe = System.Reflection.Assembly.GetExecutingAssembly().Location.Replace('\\', '/');
        var hooks = new Dictionary<string, object>();
        foreach (var name in new[] { "UserPromptSubmit", "PreToolUse", "PostToolUse", "Notification", "Stop", "SessionEnd" })
            hooks[name] = new object[] { new Dictionary<string, object> { { "hooks", new object[] { new Dictionary<string, object> { { "type", "command" }, { "command", "\"" + exe + "\" hook" }, { "timeout", 5 } } } } } };
        return new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "hooks", hooks } });
    }

    static int Out(string why)
    {
        Console.WriteLine(new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "ok", false }, { "fehler", why } }));
        return 1;
    }
}
