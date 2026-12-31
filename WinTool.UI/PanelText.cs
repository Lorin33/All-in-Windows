using System;
using WinTool.Core;

namespace WinTool.UI
{
    // A single short description per screen, also exposed to accessibility clients.
    static class PanelText
    {
        public static string Taskbar(TaskbarState state)
        {
            if (state.Paused)
                return "Оформление приостановлено. Возобновите его в предпросмотре.";
            return (state.Centered ? "Значки по центру" : "Системное расположение")
                + "   ·   "
                + (state.Grouped ? "Значки трея сгруппированы" : "Обычный трей");
        }

        public static string Monitor(bool enabled, MonitorState sample, int mask)
        {
            if (!enabled)
                return "Включите мониторинг, чтобы увидеть показатели компьютера.";
            if (sample == null)
                return "Ожидаем первый замер…";
            for (int i = 0; i < 4; i++)
                if ((mask & (1 << i)) != 0 && sample[i] < 0)
                    return "Нет данных датчика. Проверьте системные счётчики или скройте его.";
            return "Нажмите на показатель, чтобы скрыть или вернуть его в виджет.";
        }

        public static string Frames(FrameState state, int target, bool enabled)
        {
            if (!enabled)
                return "Включите островок для отображения FPS и задержки.   ·   Esc — назад";
            if (state.Latency < 0)
                return (
                        target == 3
                            ? "Для TCP нужен запущенный счётчик и активное соединение."
                            : "Нет ответа. Выберите другой адрес для пинга."
                    ) + "   ·   Esc — назад";
            return "Задержка   "
                + (state.Latency == 0 ? "<1" : state.Latency.ToString())
                + " мс   ·   Esc — назад к мониторингу";
        }

        public static string Folder(FolderState grid)
        {
            return grid.Denied ? "Проверьте доступ и нажмите F5" : "Добавьте файлы и нажмите F5";
        }

        public static string Playback(PlaybackState playback)
        {
            if (!playback.Empty)
                return "Выберите источник, чтобы сменить плеер. Обложка открывает файлы.";
            return playback.Remote
                ? "Запустите музыку в выбранном приложении или смените источник."
                : "Нажмите «Файлы» или «Папка», чтобы начать воспроизведение.";
        }
    }
}
