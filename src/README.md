# Исходный код FixIT

Откройте [FixIT.sln](../FixIT.sln). Запускаемый проект — [FixIT/FixIT.csproj](FixIT/FixIT.csproj).

`MainWindow.xaml` определяет внешний вид первого экрана. `MainWindow.xaml.cs` управляет загрузкой и сообщениями. `Data/DatabaseService.cs` содержит запрос к SQL Server через ADO.NET.

`CustomersWindow.xaml` и `CustomersWindow.xaml.cs` содержат формы добавления клиентов и устройств с выбором владельца. Проверка полей и SQL-команды сохранения находятся в `Data/DatabaseService.cs`.

`RepairWindow` содержит карточку ремонта. `Data/Repairs.cs` выполняет поиск, сохранение заявки с проверкой версии и запись истории в транзакции. `Theme.xaml` задаёт общие стили элементов интерфейса.

Настройка подключения и команды запуска приведены в [README](../README.md).

ReportWindow содержит выбор периода и представление отчёта. Data/Reports.cs выполняет параметризованный агрегирующий запрос с согласованным чтением заявок и услуг.
