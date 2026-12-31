// zackctl mcp: dieselben funktionen als mcp-server (stdio, eine json-zeile pro nachricht) für codex, chatgpt & co
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

static partial class ZackCtl
{
    static int Mcp(string who)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        string line;
        while ((line = input.ReadLine()) != null)
        {
            object id = null;
            try
            {
                var msg = json.Deserialize<Dictionary<string, object>>(line);
                if (!msg.TryGetValue("id", out id)) continue; // benachrichtigungen brauchen keine antwort
                var p = msg.ContainsKey("params") ? msg["params"] as Dictionary<string, object> : null;
                object result;
                switch (Field(msg, "method"))
                {
                    case "initialize":
                        var version = Field(p, "protocolVersion");
                        result = Obj("protocolVersion", version != "" ? version : "2025-06-18", "capabilities", Obj("tools", Obj()),
                            "serverInfo", Obj("name", "zack", "version", "1"),
                            "instructions", "zack zeigt dem user oben am bildschirm, was du machst. melde status bei jedem arbeitsschritt, fertig am ende und frage, bevor du wartest. "
                                + "ein feld zuruf in einer antwort ist eine nachricht vom user. stopp=true heißt: aufhören und warten. die buttons ersetzen keine freigabe.");
                        break;
                    case "ping": result = Obj(); break;
                    case "tools/list": result = Obj("tools", Tools()); break;
                    case "tools/call":
                        var answer = Call(who, Field(p, "name"), p.ContainsKey("arguments") ? p["arguments"] as Dictionary<string, object> : null);
                        result = Obj("content", new object[] { Obj("type", "text", "text", answer) }, "isError", !answer.Contains("\"ok\":true"));
                        break;
                    default:
                        Console.WriteLine(json.Serialize(Obj("jsonrpc", "2.0", "id", id, "error", Obj("code", -32601, "message", "unbekannte methode"))));
                        continue;
                }
                Console.WriteLine(json.Serialize(Obj("jsonrpc", "2.0", "id", id, "result", result)));
            }
            catch (Exception ex) { Console.WriteLine(json.Serialize(Obj("jsonrpc", "2.0", "id", id, "error", Obj("code", -32603, "message", ex.Message)))); }
        }
        return 0;
    }

    static Dictionary<string, object> Obj(params object[] pairs)
    {
        var d = new Dictionary<string, object>();
        for (int i = 0; i < pairs.Length; i += 2) d[(string)pairs[i]] = pairs[i + 1];
        return d;
    }

    // props: "name:typ:beschreibung", ein ! hinter dem namen = pflicht
    static object Tool(string name, string description, params string[] props)
    {
        var properties = Obj();
        var required = new List<string>();
        foreach (var prop in props)
        {
            var part = prop.Split(':');
            var key = part[0].TrimEnd('!');
            if (part[0].EndsWith("!")) required.Add(key);
            properties[key] = part[1] == "liste" ? Obj("type", "array", "items", Obj("type", "string"), "description", part[2]) : Obj("type", part[1], "description", part[2]);
        }
        return Obj("name", name, "description", description, "inputSchema", Obj("type", "object", "properties", properties, "required", required.ToArray()));
    }

    static object[] Tools()
    {
        return new[]
        {
            Tool("status", "zwischenstand in der insel des users anzeigen", "text!:string:kurz, was du grad machst", "schritt:integer:aktueller schritt", "von:integer:schritte insgesamt", "info:string:zweite zeile mit details"),
            Tool("fertig", "fertig-meldung mit ton", "text!:string:was fertig ist", "info:string:details"),
            Tool("frage", "dem user sagen, dass du wartest. mit wahl: buttons in der insel, wartet auf den klick (keine freigaben!)", "text!:string:die frage", "wahl:liste:bis zu 4 antworten", "info:string:details"),
            Tool("fenster", "offene fenster mit position"),
            Tool("apps", "installierte apps suchen", "suche:string:teil des namens"),
            Tool("oeffnen", "app starten (nur bei eindeutigem treffer)", "name!:string:name der app"),
            Tool("erinnere", "dem user eine erinnerung oder notiz anlegen (nur wenn er das will)", "text!:string:z. b. 'in 10 min pizza' oder 'um 18:30 zocken'; ohne zeit wird es eine notiz"),
            Tool("musik", "wiedergabe steuern", "aktion!:string:toggle, next oder prev"),
        };
    }

    static string Call(string who, string tool, Dictionary<string, object> args)
    {
        var send = new Dictionary<string, string> { { "cmd", tool }, { "wer", who }, { "id", "" }, { "info", Field(args, "info") } };
        send["text"] = Field(args, tool == "apps" ? "suche" : tool == "oeffnen" ? "name" : tool == "musik" ? "aktion" : "text");
        int step, of;
        if (int.TryParse(Field(args, "schritt"), out step) && int.TryParse(Field(args, "von"), out of) && of > 0)
            send["p"] = (100 * Math.Max(0, Math.Min(step - 1, of)) / of).ToString();
        var choices = args != null && args.ContainsKey("wahl") ? args["wahl"] as System.Collections.IEnumerable : null;
        if (tool == "frage" && choices != null)
        {
            var list = choices.Cast<object>().Select(c => Convert.ToString(c).Replace(',', ' ')).ToArray();
            if (list.Length > 0) send["wahl"] = string.Join(",", list);
        }
        if (!new[] { "status", "fertig", "frage", "fenster", "apps", "oeffnen", "musik", "erinnere" }.Contains(tool)) return "{\"ok\":false,\"fehler\":\"unbekanntes tool\"}";
        try
        {
            var answer = Send(send, 2000);
            return send.ContainsKey("wahl") ? WaitForClick(send, answer, 300) : answer;
        }
        catch (TimeoutException) { return "{\"ok\":false,\"fehler\":\"zack läuft nicht\"}"; }
    }
}
