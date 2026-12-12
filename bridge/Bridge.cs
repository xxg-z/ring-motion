using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO.Ports;
using System.Net;
using System.Text;
using System.Threading;

// ============================================================
//  RingPulseBridge —— ESP32 串口 → Unity 可读的本地 HTTP 接口
// ------------------------------------------------------------
//  上行帧（RingFitPro v6，10 字段）：
//    $seq,deform,pitch,roll,yaw,strain,step,hr,btn,flags
//  兼容：
//    v5  $seq,deform,pitch,roll,yaw      （5 字段）
//    v4  $seq,deform,pitch,roll          （4 字段）
//  缺的字段一律按 0 处理，所以老固件也能跑。
//
//  下行：GET /cmd?c=<命令>   —— 原样转发到串口（加换行）
//        GET /data           —— 当前一帧的 JSON 快照
//        GET /ping           —— 探活
//
//  用法：RingPulseBridge.exe [COM3|AUTO] [8124]
// ============================================================
class RingPulseBridge
{
    static readonly object gate = new object();

    static double force = 0, pitch = 0, roll = 0, yaw = 0;
    static double strain = 0, step = 0, hr = 0;
    static int btn = 0, flags = 0;
    static long seq = 0;
    static string lastLine = "";
    static DateTime lastData = DateTime.MinValue;
    static string portChosen = "";
    static SerialPort sp;
    static volatile bool running = true;

    static void Main(string[] args)
    {
        string portName = args.Length > 0 ? args[0] : "AUTO";
        int httpPort = 8124;
        if (args.Length > 1) int.TryParse(args[1], out httpPort);
        if (httpPort <= 0) httpPort = 8124;

        Console.WriteLine("RingPulseBridge  (protocol: $seq,deform,pitch,roll,yaw,strain,step,hr,btn,flags)");

        List<string> names = new List<string>(SerialPort.GetPortNames());
        names.Sort(StringComparer.OrdinalIgnoreCase);

        if (!string.Equals(portName, "AUTO", StringComparison.OrdinalIgnoreCase))
        {
            if (names.Contains(portName))
            {
                if (TryOpenAndValidate(portName)) portChosen = portName;
                else Console.WriteLine("串口 " + portName + " 没有健身环数据，继续自动扫描...");
            }
            else Console.WriteLine("没找到串口 " + portName + "，继续自动扫描...");
        }

        if (portChosen == "")
        {
            foreach (var n in names)
            {
                if (TryOpenAndValidate(n)) { portChosen = n; break; }
            }
        }

        if (sp == null || !sp.IsOpen)
        {
            Console.WriteLine("ERROR: 没有可用的串口（找到的串口: " + string.Join(",", names.ToArray()) + "）");
            Console.WriteLine("排查：1) 板子 USB 插好没  2) Arduino 串口监视器关了没  3) 换根数据线");
            Console.WriteLine("按任意键退出...");
            try { Console.ReadKey(true); } catch { }
            return;
        }

        Console.WriteLine("BRIDGE OK  port=" + portChosen + "  http=http://127.0.0.1:" + httpPort + "/data");

        Thread reader = new Thread(ReadLoop);
        reader.IsBackground = true;
        reader.Start();

        HttpListener listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:" + httpPort + "/");
        try { listener.Start(); }
        catch (Exception e)
        {
            Console.WriteLine("ERROR: 无法监听端口 " + httpPort + " : " + e.Message);
            Console.WriteLine("（通常已经开了一个桥接窗口，把旧的关掉）");
            try { Console.ReadKey(true); } catch { }
            return;
        }

        while (running)
        {
            HttpListenerContext ctx;
            try { ctx = listener.GetContext(); }
            catch { break; }
            try { Handle(ctx); }
            catch (Exception e) { try { Respond(ctx, "{\"ok\":false,\"err\":\"" + Esc(e.Message) + "\"}"); } catch { } }
        }
    }

    static bool TryOpenAndValidate(string name)
    {
        SerialPort p = null;
        try
        {
            p = new SerialPort(name, 115200, Parity.None, 8, StopBits.One);
            p.ReadTimeout = 300;
            p.NewLine = "\n";
            p.Open();
        }
        catch (Exception e)
        {
            Console.WriteLine("  打开 " + name + " 失败: " + e.Message);
            if (p != null) { try { p.Close(); } catch { } }
            return false;
        }

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 2000)
        {
            try
            {
                int b = p.ReadByte();
                if (b == '$') { sp = p; return true; }
            }
            catch (TimeoutException) { }
            catch (Exception) { break; }
        }

        Console.WriteLine("  " + name + " 上 2 秒内没收到数据帧，跳过");
        try { p.Close(); } catch { }
        return false;
    }

    static void ReadLoop()
    {
        var buf = new StringBuilder();
        while (running && sp != null && sp.IsOpen)
        {
            try
            {
                int b = sp.ReadByte();
                if (b < 0) continue;
                if (b == '\n')
                {
                    string line = buf.ToString().Trim('\r', ' ');
                    buf.Length = 0;
                    if (line.Length > 1) Parse(line);
                }
                else if (b != '\r')
                {
                    buf.Append((char)b);
                    if (buf.Length > 512) buf.Length = 0;   // 防串口垃圾把内存吃满
                }
            }
            catch (TimeoutException) { }
            catch (Exception) { Thread.Sleep(50); }
        }
    }

    static double Num(string[] p, int i, double fallback)
    {
        if (i >= p.Length) return fallback;
        double v;
        if (double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return fallback;
    }

    static void Parse(string line)
    {
        lock (gate)
        {
            lastLine = line;
            if (line[0] != '$') return;

            string[] p = line.Substring(1).Split(',');
            if (p.Length < 2) return;

            double f = Num(p, 1, double.NaN);
            if (double.IsNaN(f)) return;

            force  = Math.Max(-1.6, Math.Min(1.6, f));
            pitch  = Num(p, 2, 0);
            roll   = Num(p, 3, 0);
            yaw    = Num(p, 4, 0);
            strain = Num(p, 5, 0);
            step   = Num(p, 6, 0);
            hr     = Num(p, 7, 0);
            btn    = (int)Num(p, 8, 0);
            flags  = (int)Num(p, 9, 0);
            seq++;
            lastData = DateTime.Now;
        }
    }

    static void Handle(HttpListenerContext ctx)
    {
        string path = ctx.Request.Url.AbsolutePath.TrimEnd('/').ToLowerInvariant();
        string cmd = ctx.Request.QueryString["c"];

        if (path == "/cmd" && cmd != null)
        {
            try
            {
                if (sp != null && sp.IsOpen) sp.Write(cmd + "\n");
                Respond(ctx, "{\"ok\":true,\"sent\":\"" + Esc(cmd) + "\"}");
            }
            catch (Exception e) { Respond(ctx, "{\"ok\":false,\"err\":\"" + Esc(e.Message) + "\"}"); }
            return;
        }
        if (path == "/ping")
        {
            Respond(ctx, "{\"ok\":true,\"port\":\"" + Esc(portChosen) + "\"}");
            return;
        }

        double f, a, b, y, st, sp2, h;
        int bt, fl;
        long s;
        string ll;
        int ageMs;
        lock (gate)
        {
            f = force; a = pitch; b = roll; y = yaw;
            st = strain; sp2 = step; h = hr; bt = btn; fl = flags;
            s = seq; ll = lastLine;
            ageMs = lastData == DateTime.MinValue ? -1 : (int)(DateTime.Now - lastData).TotalMilliseconds;
        }

        var sb = new StringBuilder();
        sb.Append("{\"ok\":true,");
        sb.Append("\"force\":").Append(f.ToString("0.000", CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"pitch\":").Append(a.ToString("0.0", CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"roll\":").Append(b.ToString("0.0", CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"yaw\":").Append(y.ToString("0.0", CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"strain\":").Append(((long)st).ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"step\":").Append(((int)sp2).ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"hr\":").Append(((int)h).ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"btn\":").Append(bt.ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"flags\":").Append(fl.ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"seq\":").Append(s.ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"age\":").Append(ageMs.ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append("\"raw\":\"").Append(Esc(ll)).Append("\"}");
        Respond(ctx, sb.ToString());
    }

    static void Respond(HttpListenerContext ctx, string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
        ctx.Response.Headers["Cache-Control"] = "no-store";
        ctx.Response.ContentType = "application/json; charset=utf-8";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        ctx.Response.OutputStream.Close();
    }

    static string Esc(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
    }
}
