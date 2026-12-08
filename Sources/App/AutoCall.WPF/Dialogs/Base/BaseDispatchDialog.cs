using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using AutoCall.Common;
using AutoCall.Common.Loggers;
using AutoDispatch.Dtos.Enums;
using AutoDispatch.Logic.Services;
using Telerik.Windows.Controls;

namespace AutoCall.WPF.Dialogs {
    public abstract class BaseDispatchDialog : Window {
        protected abstract RadProgressBar ProgressBar { get; }
        protected abstract TextBlock ErrorTextBlock { get; }
        protected abstract Button OkButton { get; }
        protected abstract Button CloseButton { get; }

        private List<string> _errors = new List<string>();

        public BaseDispatchDialog() { 
            StackLogger.Push($"{this.GetType().Name}.ctor");
        }

        protected override void OnSourceInitialized(EventArgs e) {
            base.OnSourceInitialized(e);

            var rand = new Random();
            this.Left += rand.Next(50);
            this.Top += rand.Next(50);

            // лента действий сессии (AI/wiki/logging.md п. 1): какое окно открыто; у окон груза, карриера и брокера — с объектом (п. 4.1)
            var what = LogObject;
            UiLogger.Information("Dialog {Dialog} opened{Object}", GetType().Name, what == null ? "" : $": {what}");
        }

        protected override void OnClosed(EventArgs e) {
            base.OnClosed(e);
            var result = LogResult;
            var what = LogObject;
            UiLogger.Information("Dialog {Dialog} closed: {Result}{Object}", GetType().Name, result == true ? "OK" : result == false ? "Cancel" : "closed",
                what == null ? "" : $", {what}");
        }

        /// <summary>
        ///     Объект окна для записей «Dialog … opened / closed» (номер и Id); null — без объекта </summary>
        protected virtual string LogObject => null;

        /// <summary>
        ///     Итог окна для записи «Dialog … closed»: немодальные окна (Show) DialogResult не имеют — переопределяют </summary>
        protected virtual bool? LogResult => DialogResult;

        private static Serilog.ILogger UiLogger => Serilog.Log.ForContext(LogProperties.Scope, LogScopes.Ui);

        public virtual void BusyStart(string message = null) {
            ProgressBar.Visibility = Visibility.Visible;
            if (OkButton != null) {
                OkButton.IsEnabled = false;
            }
            CloseButton.IsEnabled = false;
            ErrorTextBlock.Visibility = Visibility.Hidden;
            _errors.Clear();
            ErrorTextBlock.Text = String.Empty;
        }

        public virtual void BusyFinish() {
            ProgressBar.Visibility = Visibility.Collapsed;
            if (OkButton != null) {
                OkButton.IsEnabled = true;
            }
            CloseButton.IsEnabled = true;
        }

        public async Task SaveCompleted<T>(ViewModelWrapper<T> wrapper, bool close = true) {
            if (this.Dispatcher.CheckAccess() == false) {
                await Dispatcher.InvokeAsync(async () => await SaveCompleted(wrapper, close));
                return;
            }
            BusyFinish();
            if (wrapper.Status == ResponseStatus.Success) {
                if (this.DialogResult == null && close == true)
                    DialogResult = true;
            } else {
                ErrorTextBlock.Visibility = Visibility.Visible;
                _errors.Add(wrapper.MessageError);
                ErrorTextBlock.Text = String.Join("\n", _errors);
                LogErrorShown(wrapper.MessageError);
            }
        }

        public async Task SaveCompleted<T, F>(ViewModelWrapper<T> wrapper1, ViewModelWrapper<F> wrapper2, bool close = true) {
            if (this.Dispatcher.CheckAccess() == false) {
                await Dispatcher.InvokeAsync(async () => await SaveCompleted(wrapper1, wrapper2, close));
                return;
            }
            BusyFinish();

            if (wrapper1.Status == ResponseStatus.Success && wrapper2.Status == ResponseStatus.Success) {
                if (this.DialogResult == null && close == true)
                    DialogResult = true;
            } else {
                ErrorTextBlock.Visibility = Visibility.Visible;
                if (wrapper1.MessageError != null) {
                    _errors.Add(wrapper1.MessageError);
                }
                if (wrapper2.MessageError != null) {
                    _errors.Add(wrapper2.MessageError);
                }
                ErrorTextBlock.Text = String.Join("\n", _errors);
                LogErrorShown(String.Join("; ", new[] { wrapper1.MessageError, wrapper2.MessageError }.Where(m => m != null)));
            }
        }

        /// <summary>
        ///     Ошибка сохранения, показанная в самом окне (не MessageBoxEx) — тоже то, что видел пользователь </summary>
        private void LogErrorShown(string message) {
            UiLogger.Warning("Dialog {Dialog} error shown: {Message}", GetType().Name, message);
        }
    }
}
