using Microsoft.EntityFrameworkCore;
using PumpYaqobi.Application.Security;
using PumpYaqobi.Application.Services;
using PumpYaqobi.Domain.Entities;
using PumpYaqobi.Domain.Enums;
using PumpYaqobi.Services.Data;
using Xunit;

namespace PumpYaqobi.Tests;

public sealed class AttendanceWindowTests
{
    [Fact]
    public async Task Month_seek_and_pages_keep_overnight_hours_and_employee_totals()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pump-att-{Guid.NewGuid():N}.db");
        var dbf = new PumpDbFactory(path);
        try
        {
            dbf.EnsureReady();
            var session = new UserSession();
            session.SignIn(UserRole.Admin, "آزمون");
            var perm = new PermissionService(session);
            var service = new AttendanceDataService(dbf, perm, new TrashService(dbf, perm, session));
            var calc = new AttendanceService();
            var a = await service.AddStaffAsync("A", 1000m);
            var b = await service.AddStaffAsync("B", 1500m);
            using var db = dbf.Create();
            for (int i = 0; i < 521; i++)
                db.Attendance.Add(new AttendanceRow
                {
                    StaffId = i % 2 == 0 ? a.Id : b.Id,
                    DateShamsi = i == 0 ? "1401/02/01" : i < 380 ? "1405/01/05" : "1405/01/21",
                    DateKey = i == 0 ? 14010201 : i < 380 ? 14050105 : 14050121,
                    In = "22:01", Out = i % 3 == 0 ? null : "06:22"
                });
            await db.SaveChangesAsync();
            Assert.Equal(new[] { "1401/02", "1405/01" }, (await service.MonthsAsync()).OrderBy(x => x));
            const string month = "1405/01";
            var full = await service.RowsAsync(month);
            var page = service.ReadPage(month);
            var ids = new List<long>();
            while (true)
            {
                Assert.InRange(page.Rows.Count, 1, AttendanceDataService.PageSize);
                ids.AddRange(page.Rows.Select(r => r.Id));
                if (!page.More) break;
                var last = page.Rows[^1];
                var next = service.ReadPage(month, (last.DateKey, last.Id));
                var first = next.Rows.First();
                var back = service.ReadPage(month, (first.DateKey, first.Id), previous: true);
                Assert.Equal(page.Rows.Select(r => r.Id), back.Rows.Select(r => r.Id));
                page = next;
            }
            Assert.Equal(full.OrderBy(r => r.DateKey).ThenBy(r => r.Id).Select(r => r.Id), ids);
            // An exact first page on one day must not acquire a previous
            // page just because the database contains older months.
            var secondHead = full.OrderBy(r => r.DateKey).ThenBy(r => r.Id).ElementAt(AttendanceDataService.PageSize);
            var backToFirst = service.ReadPage(month, (secondHead.DateKey, secondHead.Id), true);
            Assert.False(backToFirst.More);
            Assert.Equal(ids.Take(AttendanceDataService.PageSize), backToFirst.Rows.Select(r => r.Id));
            Assert.Empty(service.ReadPage(month, (14050101, long.MaxValue), true).Rows);
            Assert.Empty(service.ReadPage(month, (14010201, long.MaxValue), true).Rows);
            Assert.Empty(service.ReadPage(month, (14051201, 1L)).Rows);
            Assert.Equal(ids.Take(AttendanceDataService.PageSize),
                service.ReadPage(month, (14010201, 1L)).Rows.Select(r => r.Id));
            var summary = service.ReadHours(month, calc, default);
            Assert.Equal(full.Count, summary.Count);
            Assert.Equal(full.Sum(calc.Hours), summary.Hours);
            foreach (var person in new[] { a, b })
            {
                var expected = calc.Month(person, full, Array.Empty<SalaryPayment>(), Array.Empty<StaffShortage>(), month);
                Assert.Equal((expected.Days, expected.Hours), summary.Staff[person.Id]);
            }
            Assert.Throws<OperationCanceledException>(() => service.ReadHours(month, calc, new CancellationToken(true)));
        }
        finally
        {
            using var cleanup = dbf.Create();
            Microsoft.Data.Sqlite.SqliteConnection.ClearPool(
                (Microsoft.Data.Sqlite.SqliteConnection)cleanup.Database.GetDbConnection());
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
