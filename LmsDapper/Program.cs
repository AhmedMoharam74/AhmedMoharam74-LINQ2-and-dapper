
using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

// ================= CONNECTION =================

var currentDirectory = Directory.GetCurrentDirectory();

var appSettingsPath = File.Exists(
    Path.Combine(currentDirectory, "appsettings.json"))
    ? Path.Combine(currentDirectory, "appsettings.json")
    : Path.Combine(currentDirectory, "LmsDapper", "appsettings.json");

if (!File.Exists(appSettingsPath))
    throw new FileNotFoundException(
        $"appsettings.json not found: {appSettingsPath}");

var configuration = new ConfigurationBuilder()
    .SetBasePath(Path.GetDirectoryName(appSettingsPath)!)
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var connectionString =
    configuration.GetConnectionString("DefaultConnection");

using var connection = new SqlConnection(connectionString);
await connection.OpenAsync();

Console.WriteLine("Connected to database!");

// ================= D01 =================
// Course Search + Pagination

Console.WriteLine("\n========== D01 ==========");

async Task<IEnumerable<CourseRow>> SearchCourses(
    string? departmentCode,
    string? title,
    decimal? minimumHours,
    int page)
{
    var parameters = new DynamicParameters();

    var sql = @"
        SELECT
            c.Code,
            c.Title,
            c.CreditHours,
            d.Name AS DepartmentName
        FROM academic.Courses c
        INNER JOIN academic.Departments d
            ON c.DepartmentId = d.Id
        WHERE 1 = 1";

    if (!string.IsNullOrWhiteSpace(departmentCode))
    {
        sql += " AND d.Code = @DepartmentCode";
        parameters.Add("DepartmentCode", departmentCode);
    }

    if (!string.IsNullOrWhiteSpace(title))
    {
        sql += " AND c.Title LIKE @Title";
        parameters.Add("Title", $"%{title}%");
    }

    if (minimumHours.HasValue)
    {
        sql += " AND c.CreditHours >= @MinimumHours";
        parameters.Add("MinimumHours", minimumHours);
    }

    sql += @"
        ORDER BY c.Title, c.Id
        OFFSET @Offset ROWS
        FETCH NEXT @PageSize ROWS ONLY";

    parameters.Add("Offset", (page - 1) * 10);
    parameters.Add("PageSize", 10);

    return await connection.QueryAsync<CourseRow>(
        sql, parameters);
}

var page1 = await SearchCourses("CS", "data", 3, 1);
var page2 = await SearchCourses(null, null, null, 2);

Console.WriteLine("Page 1:");

foreach (var course in page1)
{
    Console.WriteLine(
        $"{course.Code} | {course.Title} | " +
        $"{course.CreditHours} | {course.DepartmentName}");
}

Console.WriteLine("Page 2:");

foreach (var course in page2)
{
    Console.WriteLine(
        $"{course.Code} | {course.Title} | " +
        $"{course.CreditHours} | {course.DepartmentName}");
}


// ================= D02 =================
// Login Screen

Console.WriteLine("\n========== D02 ==========");

var existingEmail = await connection.QueryFirstAsync<string>(
    @"SELECT TOP (1) Email
      FROM identity.Users
      WHERE IsDeleted = 0
      ORDER BY Id");

async Task CheckLogin(string email)
{
    var user = await connection.QuerySingleOrDefaultAsync<LoginUser>(
        @"SELECT Id, FirstName, Status
          FROM identity.Users
          WHERE Email = @Email
          AND IsDeleted = 0",
        new { Email = email });

    if (user is not null)
        Console.WriteLine($"welcome {user.FirstName}");
    else
        Console.WriteLine("wrong e-mail or password");
}

await CheckLogin(existingEmail);
await CheckLogin("ghost@simulation.academy");


// ================= D03 =================
// Insert + Update Course

Console.WriteLine("\n========== D03 ==========");

var departmentId = await connection.QuerySingleAsync<int>(
    @"SELECT Id
      FROM academic.Departments
      WHERE Code = @Code",
    new { Code = "CS" });

for (var run = 1; run <= 2; run++)
{
    var courseId = await connection.QueryFirstOrDefaultAsync<int?>(
        @"SELECT Id
          FROM academic.Courses
          WHERE Code = @Code",
        new { Code = "CS999" });

    if (courseId is null)
    {
        courseId = await connection.ExecuteScalarAsync<int>(
            @"INSERT INTO academic.Courses
                (DepartmentId, Code, Title, CreditHours,
                 PassingScore, IsActive, CreatedAtUtc)
              OUTPUT INSERTED.Id
              VALUES
                (@DepartmentId, @Code, @Title, @Hours,
                 @PassingScore, @IsActive, SYSUTCDATETIME())",
            new
            {
                DepartmentId = departmentId,
                Code = "CS999",
                Title = "Cloud Security",
                Hours = 3m,
                PassingScore = 60m,
                IsActive = true
            });

        Console.WriteLine($"created CS999, Id {courseId}");
    }
    else
    {
        Console.WriteLine(
            $"CS999 already exists (Id {courseId})");
    }

    var updated = await connection.ExecuteAsync(
        @"UPDATE academic.Courses
          SET Title = @Title,
              CreditHours = @Hours
          WHERE Id = @Id
          AND (Title <> @Title OR CreditHours <> @Hours)",
        new
        {
            Id = courseId,
            Title = "Cloud Security Engineering",
            Hours = 4m
        });

    Console.WriteLine($"{updated} row(s) updated");

    var savedCourse = await connection.QuerySingleAsync<Course>(
        @"SELECT *
          FROM academic.Courses
          WHERE Id = @Id",
        new { Id = courseId });

    Console.WriteLine(
        $"{savedCourse.Code} | {savedCourse.Title} | " +
        $"{savedCourse.CreditHours} h");
}


// ================= D04 =================
// Dean Dashboard

Console.WriteLine("\n========== D04 ==========");

var dashboard = await connection.QuerySingleAsync<Dashboard>(
    @"DECLARE @CurrentTermId INT =
      (
          SELECT TOP (1) Id
          FROM delivery.AcademicTerms
          WHERE Status = @TermStatus
          ORDER BY AcademicYear DESC, Id DESC
      );

      SELECT
          (
              SELECT COUNT(*)
              FROM identity.StudentProfiles sp
              INNER JOIN identity.Users u
                  ON sp.UserId = u.Id
              WHERE u.Status = @ActiveStatus
              AND u.IsDeleted = 0
          ) AS ActiveStudents,

          (
              SELECT COUNT(*)
              FROM delivery.Sections
              WHERE TermId = @CurrentTermId
              AND Status = @OpenStatus
          ) AS OpenSections,

          (
              SELECT COUNT(*)
              FROM finance.Invoices
              WHERE PaidAmount < TotalAmount
          ) AS UnpaidInvoices;",
    new
    {
        TermStatus = (byte)1,
        ActiveStatus = (byte)1,
        OpenStatus = (byte)1
    });

Console.WriteLine(
    $"{dashboard.ActiveStudents} | " +
    $"{dashboard.OpenSections} | " +
    $"{dashboard.UnpaidInvoices}");


// ================= D05 =================
// N+1 Query Problem

Console.WriteLine("\n========== D05 ==========");

var currentTermId = await connection.QuerySingleAsync<int>(
    @"SELECT TOP (1) Id
      FROM delivery.AcademicTerms
      WHERE Status = @Status
      ORDER BY AcademicYear DESC, Id DESC",
    new { Status = (byte)1 });

var oldTimer = Stopwatch.StartNew();

var sectionsOld = await connection.QueryAsync<Section>(
    @"SELECT *
      FROM delivery.Sections
      WHERE TermId = @TermId",
    new { TermId = currentTermId });

foreach (var section in sectionsOld)
{
    var course = await connection.QuerySingleAsync<Course>(
        @"SELECT *
          FROM academic.Courses
          WHERE Id = @Id",
        new { Id = section.CourseId });

    var students = await connection.ExecuteScalarAsync<int>(
        @"SELECT COUNT(*)
          FROM delivery.Enrollments
          WHERE SectionId = @Id",
        new { Id = section.Id });

    Console.WriteLine(
        $"{section.SectionCode} | {course.Code} | " +
        $"{course.Title} | {students}");
}

oldTimer.Stop();

var newTimer = Stopwatch.StartNew();

var optimizedRows = await connection.QueryAsync(
    @"SELECT
          s.SectionCode,
          c.Code,
          c.Title,
          (
              SELECT COUNT(*)
              FROM delivery.Enrollments e
              WHERE e.SectionId = s.Id
          ) AS StudentCount
      FROM delivery.Sections s
      INNER JOIN academic.Courses c
          ON s.CourseId = c.Id
      WHERE s.TermId = @TermId
      ORDER BY s.SectionCode",
    new { TermId = currentTermId });

foreach (var row in optimizedRows)
{
    Console.WriteLine(
        $"{row.SectionCode} | {row.Code} | " +
        $"{row.Title} | {row.StudentCount}");
}

newTimer.Stop();

Console.WriteLine($"Old: {oldTimer.ElapsedMilliseconds} ms");
Console.WriteLine($"New: {newTimer.ElapsedMilliseconds} ms");


// ================= D06 =================
// Multi Mapping

Console.WriteLine("\n========== D06 ==========");

var sectionsWithCourses =
    await connection.QueryAsync<Section, Course, Section>(
        @"SELECT
              s.Id,
              s.CourseId,
              s.TermId,
              s.SectionCode,
              c.Id,
              c.DepartmentId,
              c.Code,
              c.Title,
              c.CreditHours,
              c.IsActive
          FROM delivery.Sections s
          INNER JOIN academic.Courses c
              ON s.CourseId = c.Id
          WHERE s.TermId = @TermId
          ORDER BY s.SectionCode",
        (section, course) =>
        {
            section.Course = course;
            return section;
        },
        new { TermId = currentTermId });

foreach (var section in sectionsWithCourses)
{
    Console.WriteLine(
        $"{section.SectionCode} → {section.Course.Title}");
}


// ================= D07 =================
// Multi Mapping + splitOn

Console.WriteLine("\n========== D07 ==========");

var currentInvoices =
    await connection.QueryAsync<Invoice, StudentProfile, User, Invoice>(
        @"SELECT TOP (10)
              i.Id,
              i.InvoiceNumber,
              i.StudentId,
              i.TermId,
              i.TotalAmount,
              i.PaidAmount,

              sp.StudentNumber,
              sp.UserId,

              u.FirstName,
              u.LastName,
              u.Email

          FROM finance.Invoices i

          INNER JOIN identity.StudentProfiles sp
              ON i.StudentId = sp.Id

          INNER JOIN identity.Users u
              ON sp.UserId = u.Id

          WHERE i.TermId = @TermId
          AND i.PaidAmount < i.TotalAmount

          ORDER BY (i.TotalAmount - i.PaidAmount) DESC",
        (invoice, student, user) =>
        {
            student.User = user;
            invoice.Student = student;
            return invoice;
        },
        new { TermId = currentTermId },
        splitOn: "StudentNumber,FirstName");

foreach (var invoice in currentInvoices)
{
    var remaining = invoice.TotalAmount - invoice.PaidAmount;

    Console.WriteLine(
        $"{invoice.InvoiceNumber} | " +
        $"{invoice.Student.StudentNumber} | " +
        $"{invoice.Student.User.FirstName} " +
        $"{invoice.Student.User.LastName} | " +
        $"{invoice.Student.User.Email} | " +
        $"{remaining:N2}");
}


// ================= D08 =================
// Cashier + Transaction

Console.WriteLine("\n========== D08 ==========");

async Task PayInvoice(decimal amount)
{
    if (amount <= 0)
    {
        Console.WriteLine(
            "rejected: amount must be more than 0");
        return;
    }

    var invoice = await connection.QueryFirstOrDefaultAsync<dynamic>(
        @"SELECT TOP (1)
              Id,
              InvoiceNumber,
              TotalAmount,
              PaidAmount
          FROM finance.Invoices
          WHERE PaidAmount < TotalAmount
          ORDER BY CreatedAtUtc, Id");

    if (invoice == null)
    {
        Console.WriteLine("No unpaid invoice found.");
        return;
    }

    long invoiceId = invoice.Id;
    string invoiceNumber = invoice.InvoiceNumber;

    decimal remaining =
        (decimal)invoice.TotalAmount -
        (decimal)invoice.PaidAmount;

    var paymentMethodId =
        await connection.QuerySingleAsync<byte>(
            @"SELECT TOP (1) Id
              FROM ref.PaymentMethods
              WHERE IsActive = 1
              ORDER BY SortOrder");

    var cashierId =
        await connection.QuerySingleAsync<long>(
            @"SELECT TOP (1) Id
              FROM identity.Users
              WHERE Email LIKE @Email
              AND IsDeleted = 0
              ORDER BY Id",
            new { Email = "staff%" });

    using var transaction = connection.BeginTransaction();

    try
    {
        var paymentId =
            await connection.ExecuteScalarAsync<long>(
                @"INSERT INTO finance.Payments
                    (InvoiceId, PaymentMethodId, Amount,
                     CurrencyCode, PaidAtUtc, CreatedByUserId,
                     CreatedAtUtc, Kind, Status)
                  OUTPUT INSERTED.Id
                  VALUES
                    (@InvoiceId, @PaymentMethodId, @Amount,
                     @CurrencyCode, SYSUTCDATETIME(), @CashierId,
                     SYSUTCDATETIME(), @Kind, @Status)",
                new
                {
                    InvoiceId = invoiceId,
                    PaymentMethodId = paymentMethodId,
                    Amount = amount,
                    CurrencyCode = "EGP",
                    CashierId = cashierId,
                    Kind = (byte)1,
                    Status = (byte)2
                },
                transaction);

        var affectedRows = await connection.ExecuteAsync(
            @"UPDATE finance.Invoices
              SET PaidAmount = PaidAmount + @Amount
              WHERE Id = @Id
              AND TotalAmount - PaidAmount >= @Amount",
            new
            {
                Id = invoiceId,
                Amount = amount
            },
            transaction);

        if (affectedRows == 0)
        {
            transaction.Rollback();

            var paymentsCount =
                await connection.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(*)
                      FROM finance.Payments
                      WHERE InvoiceId = @Id",
                    new { Id = invoiceId });

            Console.WriteLine(
                "rolled back: payment is more than the remaining amount " +
                $"(payments still {paymentsCount})");

            return;
        }

        await connection.ExecuteAsync(
            @"UPDATE finance.Invoices
              SET Status = 3
              WHERE Id = @Id
              AND PaidAmount >= TotalAmount",
            new { Id = invoiceId },
            transaction);

        transaction.Commit();

        var newRemaining = remaining - amount;

        if (newRemaining <= 0)
        {
            Console.WriteLine(
                $"payment {paymentId} recorded, " +
                $"invoice {invoiceNumber} is fully paid");
        }
        else
        {
            Console.WriteLine(
                $"payment {paymentId} recorded, " +
                $"remaining {newRemaining:N2} EGP");
        }
    }
    catch
    {
        transaction.Rollback();
        throw;
    }
}

await PayInvoice(500);

var remainingInvoice =
    await connection.QueryFirstOrDefaultAsync<decimal?>(
        @"SELECT TOP (1) TotalAmount - PaidAmount
          FROM finance.Invoices
          WHERE PaidAmount < TotalAmount
          ORDER BY CreatedAtUtc, Id");

if (remainingInvoice.HasValue)
    await PayInvoice(remainingInvoice.Value + 1);

await PayInvoice(0);

var lastRemaining =
    await connection.QueryFirstOrDefaultAsync<decimal?>(
        @"SELECT TOP (1) TotalAmount - PaidAmount
          FROM finance.Invoices
          WHERE PaidAmount < TotalAmount
          ORDER BY CreatedAtUtc, Id");

if (lastRemaining.HasValue)
    await PayInvoice(lastRemaining.Value);


// ================= D09 =================
// CS101 Statistics

Console.WriteLine("\n========== D09 ==========");

var statistics = await connection.QueryAsync<TermStats>(
    @"SELECT
          t.TermCode,

          COUNT(*) AS Enrolled,

          SUM(CASE
              WHEN es.Code = @CompletedCode THEN 1
              ELSE 0
          END) AS Completed,

          SUM(CASE
              WHEN es.Code = @FailedCode THEN 1
              ELSE 0
          END) AS Failed,

          AVG(e.FinalScore) AS AverageScore

      FROM academic.Courses c

      INNER JOIN delivery.Sections s
          ON c.Id = s.CourseId

      INNER JOIN delivery.Enrollments e
          ON s.Id = e.SectionId

      INNER JOIN ref.EnrollmentStatuses es
          ON e.EnrollmentStatusId = es.Id

      INNER JOIN delivery.AcademicTerms t
          ON s.TermId = t.Id

      WHERE c.Code = @CourseCode

      GROUP BY t.TermCode

      HAVING COUNT(*) >= @MinimumEnrollments

      ORDER BY t.TermCode",
    new
    {
        CourseCode = "CS101",
        CompletedCode = "COMPLETED",
        FailedCode = "FAILED",
        MinimumEnrollments = 20
    });

foreach (var result in statistics)
{
    Console.WriteLine(
        $"{result.TermCode} | " +
        $"{result.Enrolled} | " +
        $"{result.Completed} | " +
        $"{result.Failed} | " +
        $"{result.AverageScore:N2}");
}


// ================= D10 =================
// Retire Courses

Console.WriteLine("\n========== D10 ==========");

string[] codes =
{
    "CS999",
    "OLD101",
    "OLD102"
};

for (var run = 1; run <= 2; run++)
{
    var retired = await connection.ExecuteAsync(
        @"UPDATE academic.Courses
          SET IsActive = 0
          WHERE Code IN @Codes
          AND IsActive = 1",
        new { Codes = codes });

    Console.WriteLine(
        $"Run {run}: {retired} course(s) retired");
}

Console.WriteLine("\nAll Dapper requests finished.");


// ================= DTOs =================

public class CourseRow
{
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal CreditHours { get; set; }
    public string DepartmentName { get; set; } = "";
}

public class LoginUser
{
    public long Id { get; set; }
    public string FirstName { get; set; } = "";
    public byte Status { get; set; }
}

public class Dashboard
{
    public int ActiveStudents { get; set; }
    public int OpenSections { get; set; }
    public int UnpaidInvoices { get; set; }
}

public class Course
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal CreditHours { get; set; }
    public bool IsActive { get; set; }
}

public class Section
{
    public long Id { get; set; }
    public int CourseId { get; set; }
    public int TermId { get; set; }
    public string SectionCode { get; set; } = "";
    public Course Course { get; set; } = null!;
}

public class Invoice
{
    public long Id { get; set; }
    public string InvoiceNumber { get; set; } = "";
    public long StudentId { get; set; }
    public int TermId { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public StudentProfile Student { get; set; } = null!;
}

public class StudentProfile
{
    public long Id { get; set; }
    public string StudentNumber { get; set; } = "";
    public long UserId { get; set; }
    public User User { get; set; } = null!;
}

public class User
{
    public long Id { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
}

public class TermStats
{
    public string TermCode { get; set; } = "";
    public int Enrolled { get; set; }
    public int Completed { get; set; }
    public int Failed { get; set; }
    public decimal? AverageScore { get; set; }
}
