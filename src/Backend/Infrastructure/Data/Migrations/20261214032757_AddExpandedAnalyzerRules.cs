using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace NetScope.Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExpandedAnalyzerRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 1,
                column: "Description",
                value: "Слишком большой класс по числу значимых строк кода.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 2,
                column: "Description",
                value: "Слишком длинный метод по числу значимых строк кода.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 3,
                column: "Description",
                value: "Небезопасное формирование SQL-запроса через конкатенацию или интерполяцию строк.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 4,
                column: "Description",
                value: "Использование SELECT * в SQL-запросах вместо явного перечня столбцов.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 5,
                column: "Description",
                value: "Жёстко зашитые секреты, пароли или токены в исходном коде.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 6,
                column: "Description",
                value: "Секретные ключи и строки подключения в открытом виде в файлах конфигурации.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 7,
                column: "Description",
                value: "Небезопасная политика CORS с разрешением произвольных источников или небезопасных комбинаций.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 8,
                column: "Description",
                value: "Использование устаревших или слабых криптографических алгоритмов (MD5, SHA1, DES, RC2).");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 9,
                column: "Description",
                value: "Отключённая или безусловно одобряющая проверка TLS/SSL-сертификатов.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 10,
                column: "Description",
                value: "Проверка наличия первичного ключа у табличной сущности EF Core.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 11,
                column: "Description",
                value: "Проверка наличия навигационного свойства к главной сущности во внешнем ключе.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 12,
                column: "Description",
                value: "Обнаружение связей многие-ко-многим в модели EF Core.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 13,
                column: "Description",
                value: "Проверка наличия индекса на столбцах внешнего ключа.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 14,
                column: "Description",
                value: "Обнаружение дублирующихся индексов с одинаковым набором столбцов и фильтром.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 15,
                column: "Description",
                value: "Изолированный контейнер анализатора БД не подключён или недоступен.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 16,
                column: "Description",
                value: "В анализируемом репозитории не найдено классов DbContext EF Core.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 17,
                column: "Description",
                value: "Предупреждение статического извлечения метаданных EF Core через Roslyn.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 18,
                column: "Description",
                value: "Ошибка статического извлечения метаданных модели EF Core.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 19,
                column: "Description",
                value: "Ошибка выполнения изолированного контейнера анализатора БД.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 20,
                column: "Description",
                value: "Превышено максимальное время выполнения изолированного контейнера анализатора БД.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 21,
                column: "Description",
                value: "Внутренняя ошибка координации анализатора БД.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 22,
                column: "Description",
                value: "Обнаружена неподдерживаемая конструкция Fluent API EF Core.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 23,
                column: "Description",
                value: "Синтаксическая ошибка в файлах моделей EF Core.");

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 24,
                column: "Description",
                value: "Неоднозначное определение модели или сущности EF Core.");

            migrationBuilder.InsertData(
                table: "AnalysisRules",
                columns: new[] { "Id", "AnalyzerType", "Code", "DefaultSeverity", "Description", "IsActive", "Name" },
                values: new object[,]
                {
                    { 25, 0, "CSHARP003", 1, "Объявление async void вне обработчиков событий: исключения не перехватываются вызывающим кодом.", true, "Async Void Method" },
                    { 26, 0, "CSHARP004", 1, "Блокирующие вызовы .Result, .Wait() и .GetAwaiter().GetResult() с риском deadlock.", true, "Sync Over Async" },
                    { 27, 0, "CSHARP005", 1, "Пустой блок catch без обработки, логирования или повторного throw.", true, "Empty Catch Block" },
                    { 28, 0, "CSHARP006", 1, "Чрезмерная глубина вложенности управляющих конструкций.", true, "Deep Nesting" },
                    { 29, 0, "CSHARP007", 1, "Высокая цикломатическая сложность метода.", true, "High Cyclomatic Complexity" },
                    { 30, 0, "CSHARP008", 1, "Слишком большое количество параметров у метода.", true, "Too Many Parameters" },
                    { 31, 0, "CSHARP009", 2, "Синтаксические ошибки компилятора C# из дерева синтаксиса Roslyn.", true, "Roslyn Syntax Errors" },
                    { 32, 0, "CSHARP010", 1, "Диагностики потока управления Roslyn (CS0161, CS0162, CS0168, CS0219, CS1998).", true, "Roslyn Control Flow Diagnostics" },
                    { 33, 0, "CSHARP011", 0, "Упрощение инициализации коллекций с помощью выражений коллекций [].", true, "Collection Initialization Simplification" },
                    { 34, 0, "CSHARP012", 1, "Избыточное число зависимостей в конструкторе класса.", true, "Too Many Constructor Dependencies" },
                    { 35, 0, "CSHARP013", 0, "Отсутствует параметр CancellationToken у асинхронного метода, возвращающего Task/Task<T>.", true, "Missing CancellationToken" },
                    { 36, 3, "SEC006", 3, "Использование небезопасных десериализаторов (BinaryFormatter, TypeNameHandling и др.).", true, "Unsafe Deserialization" },
                    { 37, 3, "SEC007", 2, "Передача динамически формируемых команд или аргументов в Process.Start / ProcessStartInfo.", true, "Process Command Injection" },
                    { 38, 3, "SEC008", 1, "Использование некриптографического System.Random в контексте генерации секретов или токенов.", true, "Weak Random for Security" },
                    { 39, 3, "SEC009", 1, "Использование незашифрованного протокола http:// вместо https:// в строковых URL.", true, "HTTP Instead of HTTPS" },
                    { 40, 2, "SQL003", 3, "Выполнение DELETE или UPDATE без условия WHERE (или TRUNCATE TABLE).", true, "DELETE/UPDATE Without WHERE" },
                    { 41, 2, "SQL004", 1, "Преждевременная материализация (.ToList/.ToArray) до фильтрации или сортировки.", true, "Premature Materialization" },
                    { 42, 2, "SQL005", 1, "Синхронный вызов методов БД или EF Core внутри async-метода.", true, "Sync DB Call in Async Method" },
                    { 43, 2, "SQL006", 1, "Вызов SaveChanges/SaveChangesAsync внутри цикла вместо пакетного сохранения.", true, "SaveChanges in Loop" },
                    { 44, 1, "DB06", 0, "Строковое свойство сущности без ограничения максимальной длины.", true, "Unbounded String Column" },
                    { 45, 1, "DB07", 0, "Обнаружение каскадного удаления (DeleteBehavior.Cascade) во внешнем ключе.", true, "Cascade Delete Warning" },
                    { 46, 1, "DB08", 2, "Несоответствие базового CLR-типа внешнего ключа типу первичного ключа главной сущности.", true, "Foreign Key Type Mismatch" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 25);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 26);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 27);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 28);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 29);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 30);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 31);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 32);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 33);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 34);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 35);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 36);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 37);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 38);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 39);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 40);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 41);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 42);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 43);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 44);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 45);

            migrationBuilder.DeleteData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 46);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 1,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 2,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 3,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 4,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 5,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 6,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 7,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 8,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 9,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 10,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 11,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 12,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 13,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 14,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 15,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 16,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 17,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 18,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 19,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 20,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 21,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 22,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 23,
                column: "Description",
                value: null);

            migrationBuilder.UpdateData(
                table: "AnalysisRules",
                keyColumn: "Id",
                keyValue: 24,
                column: "Description",
                value: null);
        }
    }
}
