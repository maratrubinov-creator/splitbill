// Проверка новой версии в публичном репозитории выпусков.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SplitBill
{
    public class UpdateInfo
    {
        public int Build;
        public string Url;

        const string Latest = "https://api.github.com/repos/maratrubinov-creator/splitbill-releases/releases/latest";

        /// Номер сборки записывается в версию файла при сборке на GitHub.
        public static int Current
        {
            get { return Assembly.GetExecutingAssembly().GetName().Version.Revision; }
        }

        /// null, если установлена последняя версия. Текст ошибки понятен человеку.
        public static async Task<UpdateInfo> Check()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Latest);
            request.UserAgent = "splitbill";
            request.Accept = "application/vnd.github+json";
            string body;
            try
            {
                var pending = request.GetResponseAsync();
                if (await Task.WhenAny(pending, Task.Delay(15000)) != pending)
                {
                    request.Abort();
                    throw new ApplicationException("Сервер не отвечает. Попробуйте позже.");
                }
                using (var response = await pending)
                using (var reader = new StreamReader(response.GetResponseStream()))
                    body = await reader.ReadToEndAsync();
            }
            catch (WebException e)
            {
                var response = e.Response as HttpWebResponse;
                if (response == null) throw new ApplicationException("Нет связи. Проверьте интернет.");
                var code = (int)response.StatusCode;
                throw new ApplicationException(code == 403 || code == 429
                    ? "GitHub временно ограничил запросы. Попробуйте позже."
                    : "Сервер обновлений ответил " + code);
            }
            var json = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(body);
            var build = int.Parse(((string)json["tag_name"]).Replace("build-", ""));
            if (build <= Current) return null;
            foreach (IDictionary<string, object> asset in (IEnumerable)json["assets"])
                if ((string)asset["name"] == "splitbill-windows.zip")
                {
                    var url = (string)asset["browser_download_url"];
                    if (!url.StartsWith("https://github.com/")) break;
                    return new UpdateInfo { Build = build, Url = url };
                }
            throw new ApplicationException("В новой версии пока нет файла для этой системы");
        }

        const long MaxSize = 50 * 1000 * 1000;

        /// Скачивает архив во временную папку и возвращает путь к нему.
        public async Task<string> Download(Action<int> progress)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var path = Path.Combine(Path.GetTempPath(), "splitbill-update-" + Build + ".zip");
            var request = (HttpWebRequest)WebRequest.Create(Url);
            request.UserAgent = "splitbill";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            try
            {
                using (var response = await request.GetResponseAsync())
                using (var input = response.GetResponseStream())
                using (var output = File.Create(path))
                {
                    var total = response.ContentLength;
                    var buffer = new byte[16 * 1024];
                    long done = 0;
                    int count;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        done += count;
                        if (done > MaxSize) throw new ApplicationException("Файл обновления слишком большой");
                        output.Write(buffer, 0, count);
                        if (total > 0) progress((int)(done * 100 / total));
                    }
                }
            }
            catch (WebException)
            {
                throw new ApplicationException("Не удалось скачать обновление. Проверьте интернет.");
            }
            return path;
        }

        /// Достаёт splitbill.exe из архива в файл [target]. Проверяет, что это программа Windows.
        public static void ExtractExe(string zip, string target)
        {
            using (var archive = ZipFile.OpenRead(zip))
            {
                var entry = archive.Entries.FirstOrDefault(e => e.Name == "splitbill.exe");
                if (entry == null) throw new ApplicationException("В архиве нет splitbill.exe");
                if (entry.Length > MaxSize) throw new ApplicationException("Файл обновления слишком большой");
                entry.ExtractToFile(target, true);
            }
            var head = new byte[2];
            bool valid;
            using (var file = File.OpenRead(target))
                valid = file.Length >= 10000 && file.Read(head, 0, 2) == 2 && head[0] == 'M' && head[1] == 'Z';
            if (!valid)
            {
                File.Delete(target);
                throw new ApplicationException("Скачанный файл не похож на программу");
            }
        }

        /// Готовит новый exe рядом со старым и запускает подмену. После этого программу нужно закрыть:
        /// скрытый скрипт дождётся её выхода, заменит файл и запустит новую версию.
        public static void Apply(string zip, string exe)
        {
            var staged = exe + ".new";
            try { ExtractExe(zip, staged); }
            catch (UnauthorizedAccessException)
            {
                throw new ApplicationException("Нет прав на запись в папку программы. Переместите её, например, в «Документы».");
            }
            catch (IOException)
            {
                throw new ApplicationException("Не удалось записать файл в папку программы");
            }
            Func<string, string> quote = s => "'" + s.Replace("'", "''") + "'";
            var script = "Wait-Process -Id " + Process.GetCurrentProcess().Id + " -ErrorAction SilentlyContinue; "
                + "for ($i = 0; $i -lt 40; $i++) { try { Move-Item -LiteralPath " + quote(staged) + " -Destination "
                + quote(exe) + " -Force -ErrorAction Stop; break } catch { Start-Sleep -Milliseconds 500 } }; "
                + "Start-Process -FilePath " + quote(exe);
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand "
                    + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
    }
}
