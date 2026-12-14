// Проверка новой версии в публичном репозитории выпусков.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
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
    }
}
