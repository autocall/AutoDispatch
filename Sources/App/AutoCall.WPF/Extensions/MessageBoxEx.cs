using System;
using System.Windows;
using AutoCall.Common;

namespace AutoCall.WPF.Extensions {
    /// <summary>
    ///     Обёртка над MessageBox. Всё, что показано пользователю, попадает и в лог (Scope ui, как AutoCall V3) — иначе сообщение живёт
    ///     только на экране и по ленте сессии не понять, что пользователь видел (AI/wiki/logging.md п. 1) </summary>
    public static class MessageBoxEx {
        public static void Info(Window owner, string messge) {
            LogInfo(messge);
            MessageBox.Show(owner, messge, "Info", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        public static void Alert(Window owner, string messge) {
            LogAlert(messge);
            MessageBox.Show(owner, messge, "Alert", MessageBoxButton.OK, MessageBoxImage.Stop);
        }
        public static void Error(Window owner, string messge) {
            LogError(messge);
            MessageBox.Show(owner, messge, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        public static void Warning(Window owner, string messge) {
            LogWarning(messge);
            MessageBox.Show(owner, messge, "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public static void Info(string messge) {
            LogInfo(messge);
            MessageBox.Show(messge, "Info", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        public static void Alert(string messge) {
            LogAlert(messge);
            MessageBox.Show(messge, "Alert", MessageBoxButton.OK, MessageBoxImage.Stop);
        }
        public static void Error(string messge) {
            LogError(messge);
            MessageBox.Show(messge, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        public static void Error(string messge, string caption) {
            LogError($"{caption}: {messge}");
            MessageBox.Show(messge, caption, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        public static void Warning(string messge) {
            LogWarning(messge);
            MessageBox.Show(messge, "Warning", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        public static MessageBoxResult Question(string messge) {
            var result = MessageBox.Show(messge, "Question", MessageBoxButton.YesNo, MessageBoxImage.Question);
            Logger.Information("UI question: {Message} — {Answer:l}", messge, result.ToString());
            return result;
        }

        /// <summary>
        ///     Замена MessageBox.Show с теми же параметрами: окно то же, плюс запись в лог. Только OK — «UI message» (уровень по иконке) до показа;
        ///     с выбором (OKCancel, YesNo…) — «UI question» с ответом после показа </summary>
        public static MessageBoxResult Show(string text, string caption = "", MessageBoxButton button = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None) =>
            Show(null, text, caption, button, icon, defaultResult);

        public static MessageBoxResult Show(Window owner, string text, string caption = "", MessageBoxButton button = MessageBoxButton.OK,
            MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None) {
            var message = String.IsNullOrEmpty(caption) ? text : $"{caption}: {text}";
            if (button == MessageBoxButton.OK) {
                switch (icon) {
                    case MessageBoxImage.Error: LogError(message); break; // = Stop = Hand
                    case MessageBoxImage.Warning: LogWarning(message); break; // = Exclamation
                    default: Logger.Information("UI message: {Message}", message); break;
                }
            }
            var result = owner == null
                ? MessageBox.Show(text, caption, button, icon, defaultResult)
                : MessageBox.Show(owner, text, caption, button, icon, defaultResult);
            if (button != MessageBoxButton.OK) {
                Logger.Information("UI question: {Message} — {Answer:l}", message, result.ToString());
            }
            return result;
        }

        #region [ Logging ]

        // на сервере — Scope app.ui
        private static Serilog.ILogger Logger => Serilog.Log.ForContext(LogProperties.Scope, LogScopes.Ui);

        private static void LogInfo(string message) =>
            Logger.Information("UI info: {Message}", message);

        private static void LogAlert(string message) =>
            Logger.Warning("UI alert: {Message}", message);

        private static void LogWarning(string message) =>
            Logger.Warning("UI warning: {Message}", message);

        private static void LogError(string message) =>
            Logger.Error("UI error: {Message}", message);

        #endregion [ Logging ]
    }
}
