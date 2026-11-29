namespace WindowsCleaner
{
    partial class MainForm
    {
        void SetupHints()
        {
            tip.SetToolTip(btnScan, "Пересчитать размеры всех целей. Сканирование безопасное, ничего не удаляет.");
            tip.SetToolTip(btnCancel, "Прервать текущее сканирование или очистку.");
            tip.SetToolTip(btnClean, "Удалить только отмеченные строки. Появится подтверждение; занятые файлы пропускаются.");
            tip.SetToolTip(driveBox, "Диск для отображения свободного места. Сама очистка работает с системными кэшами.");

            tip.SetToolTip(btnRefresh, "Обновить список процессов и цифры по памяти.");
            tip.SetToolTip(btnTrim, "Попросить процессы отдать неиспользуемые страницы. Кратковременная мера, не ускоряет систему.");
            tip.SetToolTip(btnStandby, "Очистить standby-кэш Windows. Нужны права администратора; сразу после может быть чуть медленнее.");

            tip.SetToolTip(btnPagefile, "Открыть настройки виртуальной памяти Windows. Программа не меняет pagefile сама.");
            tip.SetToolTip(btnHiber, "Включить или отключить гибернацию. Отключение вернёт место hiberfil.sys, но выключит быстрый запуск.");
            tip.SetToolTip(btnRestore, "Открыть настройки защиты системы и точек восстановления.");
            tip.SetToolTip(btnDism, "Очистка компонентов Windows (DISM). Освобождает WinSxS, занимает 10–30 минут.");
            tip.SetToolTip(btnStorage, "Открыть Storage Sense — автоматическую очистку Windows.");
            tip.SetToolTip(btnCleanmgr, "Открыть встроенную «Очистку диска».");
            tip.SetToolTip(btnReport, "Сохранить TSV-отчёт: размеры целей, pagefile, hiberfil и рост за 7 дней.");

            tip.SetToolTip(btnSnapshot, "Запомнить текущее дерево папок. Потом «Сравнить» покажет новые папки.");
            tip.SetToolTip(btnCompare, "Показать папки, появившиеся после выбранного снимка, крупнее 100 МБ.");
            tip.SetToolTip(btnBig, "Показать крупные папки верхнего уровня без снимка.");
            tip.SetToolTip(btnLeftCancel, "Прервать текущий снимок или сравнение.");
            tip.SetToolTip(btnDeleteLeft, "Переместить отмеченные папки в корзину. Их можно восстановить.");
            tip.SetToolTip(leftDates, "Снимок, с которым сравнивать. Сделайте снимок перед установкой игры.");
        }
    }
}
