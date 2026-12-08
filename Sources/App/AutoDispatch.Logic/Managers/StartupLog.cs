using System;
using System.Collections.Generic;
using System.Diagnostics;
using AutoCall.Common;
using Newtonsoft.Json;

namespace AutoDispatch.Logic.Managers {
    /// <summary>
    ///     Время старта App одной записью (AI/wiki/logging.md п. 4.2): от главного окна после входа до готовности досок —
    ///     «Startup: boards ready in N s», в Details — время и размер каждого запроса старта. Без неё время старта видно только у
    ///     запросов дольше 5 с (Slow request), а размер — только в nginx access.log (bugs B10) </summary>
    public static class StartupLog {

        private static readonly object Lock = new object();
        private static readonly List<object> Requests = new List<object>();
        private static Stopwatch _watch;
        private static bool _done;

        private static Serilog.ILogger Logger => Serilog.Log.ForContext(LogProperties.Scope, LogScopes.Dispatch);

        /// <summary>
        ///     Главное окно после входа — начало отсчёта </summary>
        public static void Begin() {
            lock (Lock) {
                _watch = Stopwatch.StartNew();
                Requests.Clear();
                _done = false;
            }
        }

        /// <summary>
        ///     Запрос старта: имя, время, размер ответа после распаковки (null — неизвестен). После Complete не копится </summary>
        public static void Add(string name, TimeSpan elapsed, long? size) {
            lock (Lock) {
                if (_watch == null || _done) return;
                Requests.Add(new { name, seconds = Math.Round(elapsed.TotalSeconds, 1), size });
            }
        }

        /// <summary>
        ///     Доски загружены (DispatchBoardBase.CheckLoadCompleted) — одна запись за запуск </summary>
        public static void Complete() {
            string details;
            TimeSpan elapsed;
            lock (Lock) {
                if (_watch == null || _done) return;
                _done = true;
                elapsed = _watch.Elapsed;
                details = JsonConvert.SerializeObject(Requests);
            }
            Logger.ForContext(LogProperties.Details, details)
                .Information("Startup: boards ready in {Seconds:F1} s", elapsed.TotalSeconds);
        }
    }
}
