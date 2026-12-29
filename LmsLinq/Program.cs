
using LmsLinq;
using LmsLinq.Data;

var db = LmsDb.CreateSeeded(seed: 42);

// Q01 - COURSE DESIGNER

var q01 = db.CourseList
    .Where(course =>
        course.Department.Code == "AI" &&
        course.IsActive &&
        course.CreditHours >= 3 &&
        course.Modules.Any(module => module.IsPublished))
    .Select(course => new
    {
        course.Code,
        course.Title,
        course.CreditHours,
        PublishedModules = course.Modules.Count(module => module.IsPublished)
    })
    .OrderByDescending(course => course.CreditHours)
    .ThenBy(course => course.Title);

Console.WriteLine("\n========== Q01 ==========");
foreach (var course in q01)
{
    Console.WriteLine(
        $"{course.Code} | {course.Title} | {course.CreditHours} | {course.PublishedModules}");
}

// Q02 - HEAD OF CS DEPARTMENT

var springTerm = db.AcademicTermList
    .Single(term => term.TermCode == "2026-SPRING");

var q02 = db.SectionList
    .Where(section =>
        section.TermId == springTerm.Id &&
        section.Course.Department.Code == "CS")
    .SelectMany(
        section => section.Instructors,
        (section, assignment) => new
        {
            Instructor = assignment.Instructor,
            Section = section
        })
    .GroupBy(item => item.Instructor.Id)
    .Select(group => new
    {
        Instructor = group.First().Instructor.User.FirstName + " " +
                     group.First().Instructor.User.LastName,
        AcademicTitle = group.First().Instructor.AcademicTitle,
        Sections = group.Count(),
        DifferentCourses = group
            .Select(item => item.Section.CourseId)
            .Distinct()
            .Count()
    })
    .OrderByDescending(instructor => instructor.Sections)
    .ThenByDescending(instructor => instructor.DifferentCourses)
    .ThenBy(instructor => instructor.Instructor);

Console.WriteLine("\n========== Q02 ==========");
foreach (var instructor in q02)
{
    Console.WriteLine(
        $"{instructor.Instructor} | {instructor.AcademicTitle} | " +
        $"{instructor.Sections} | {instructor.DifferentCourses}");
}


// Q03 - QUALITY OFFICE

var q03 = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore != null)
    .GroupBy(enrollment => new
    {
        TermId = enrollment.Section.TermId,
        Term = enrollment.Section.Term.TermCode,
        Department = enrollment.Section.Course.Department.Code
    })
    .Select(group => new
    {
        group.Key.TermId,
        group.Key.Term,
        group.Key.Department,
        Graded = group.Count(),
        AverageScore = group.Average(enrollment => enrollment.FinalScore!.Value)
    })
    .Where(result => result.Graded >= 50)
    .OrderBy(result => result.TermId)
    .ThenByDescending(result => result.AverageScore)
    .ThenBy(result => result.Department);

Console.WriteLine("\n========== Q03 ==========");
foreach (var result in q03)
{
    Console.WriteLine(
        $"{result.Term} | {result.Department} | {result.Graded} | {result.AverageScore:F2}");
}


// Q04 - CFO

var q04 = db.InvoiceList
    .AggregateBy(
        invoice => invoice.StudentId,
        (Count: 0, Owed: 0m),
        (total, invoice) => (
            Count: total.Count + 1,
            Owed: total.Owed + invoice.TotalAmount - invoice.PaidAmount
        ))
    .Where(result => result.Value.Owed > 15000)
    .Select(result =>
    {
        var student = db.StudentList
            .Single(student => student.Id == result.Key);

        return new
        {
            student.StudentNumber,
            StudentName = student.User.FirstName + " " + student.User.LastName,
            Invoices = result.Value.Count,
            Owed = result.Value.Owed
        };
    })
    .OrderByDescending(student => student.Owed);

Console.WriteLine("\n========== Q04 ==========");
foreach (var student in q04)
{
    Console.WriteLine(
        $"{student.StudentNumber} | {student.StudentName} | " +
        $"{student.Invoices} | {student.Owed:N0}");
}


// Q05 - FINANCE

var q05 = db.AcademicTermList
    .LeftJoin(
        db.InvoiceList,
        term => term.Id,
        invoice => invoice.TermId,
        (term, invoice) => new
        {
            Term = term,
            Invoice = invoice
        })
    .GroupBy(item => new
    {
        item.Term.Id,
        item.Term.TermCode
    })
    .Select(group => new
    {
        TermId = group.Key.Id,
        Term = group.Key.TermCode,
        Invoices = group.Count(item => item.Invoice != null),
        Billed = group.Sum(item =>
            item.Invoice == null ? 0m : item.Invoice.TotalAmount),
        Collected = group.Sum(item =>
            item.Invoice == null ? 0m : item.Invoice.PaidAmount)
    })
    .OrderBy(result => result.TermId);

Console.WriteLine("\n========== Q05 ==========");
foreach (var result in q05)
{
    Console.WriteLine(
        $"{result.Term} | {result.Invoices} | " +
        $"{result.Billed:N0} | {result.Collected:N0}");
}


// Q06 - ACADEMIC ADVISOR


var q06 = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .SelectMany(
        failedEnrollment => db.EnrollmentList
            .Where(passedEnrollment =>
                passedEnrollment.StudentId == failedEnrollment.StudentId &&
                passedEnrollment.Section.CourseId == failedEnrollment.Section.CourseId &&
                passedEnrollment.FinalScore >= passedEnrollment.Section.Course.PassingScore &&
                failedEnrollment.FinalScore < failedEnrollment.Section.Course.PassingScore &&
                passedEnrollment.Section.Term.StartDate > failedEnrollment.Section.Term.StartDate),
        (failedEnrollment, passedEnrollment) => new
        {
            failedEnrollment.Student.StudentNumber,
            CourseCode = failedEnrollment.Section.Course.Code,
            FailedIn = failedEnrollment.Section.Term.TermCode,
            PassedIn = passedEnrollment.Section.Term.TermCode,
            PassingScore = passedEnrollment.FinalScore
        })
    .DistinctBy(result => new
    {
        result.StudentNumber,
        result.CourseCode,
        result.FailedIn,
        result.PassedIn
    })
    .OrderBy(result => result.StudentNumber)
    .ThenBy(result => result.CourseCode);

Console.WriteLine("\n========== Q06 ==========");
foreach (var result in q06)
{
    Console.WriteLine(
        $"{result.StudentNumber} | {result.CourseCode} | " +
        $"{result.FailedIn} | {result.PassedIn} | {result.PassingScore:F2}");
}


// Q07 - ACADEMIC ADVISOR

var targetStudent = db.StudentList
    .Single(student => student.StudentNumber == "S202000001");

var activeMembership = targetStudent.Memberships
    .Where(membership => membership.IsActive && !membership.IsDeleted)
    .First();

var requiredCourses = db.ProgramCourseList
    .Where(programCourse =>
        programCourse.ProgramId == activeMembership.ProgramId &&
        programCourse.IsRequired);

var completedCourseIds = db.EnrollmentList
    .Where(enrollment =>
        enrollment.StudentId == targetStudent.Id &&
        enrollment.FinalScore.HasValue &&
        enrollment.FinalScore >= enrollment.Section.Course.PassingScore)
    .Select(enrollment => enrollment.Section.CourseId);

var q07 = requiredCourses
    .ExceptBy(completedCourseIds, programCourse => programCourse.CourseId)
    .Select(programCourse => new
    {
        RecommendedTerm = programCourse.RecommendedTerm,
        CourseCode = programCourse.Course.Code,
        CourseTitle = programCourse.Course.Title
    })
    .OrderBy(course => course.RecommendedTerm)
    .ThenBy(course => course.CourseCode);

Console.WriteLine("\n========== Q07 ==========");
foreach (var course in q07)
{
    Console.WriteLine(
        $"{course.RecommendedTerm} | {course.CourseCode} | {course.CourseTitle}");
}


// Q08 - REGISTRAR

var spring2026 = db.AcademicTermList
    .Single(term => term.TermCode == "2026-SPRING");

var busiestSection = db.SectionList
    .Where(section => section.TermId == spring2026.Id)
    .MaxBy(section => section.Enrollments.Count);

var instructorEmails = db.SectionInstructorList
    .Where(assignment => assignment.SectionId == busiestSection!.Id)
    .Select(assignment => new
    {
        Section = busiestSection.SectionCode,
        Role = "Instructor",
        Email = assignment.Instructor.User.Email
    });

var studentEmails = busiestSection!.Enrollments
    .Select(enrollment => new
    {
        Section = busiestSection.SectionCode,
        Role = "Student",
        Email = enrollment.Student.User.Email
    });

var q08 = instructorEmails
    .UnionBy(studentEmails, person => person.Email)
    .OrderBy(person => person.Role)
    .ThenBy(person => person.Email);

Console.WriteLine("\n========== Q08 ==========");
foreach (var person in q08)
{
    Console.WriteLine(
        $"{person.Section} | {person.Role} | {person.Email}");
}



// Q09 - REGISTRAR

var csStudents = db.StudentList
    .Where(student => student.Memberships
        .Any(membership =>
            membership.IsActive &&
            membership.Program.Department.Code == "CS"))
    .Select(student => student.Id)
    .ToHashSet();

var passedPrerequisites = db.EnrollmentList
    .Where(enrollment =>
        enrollment.FinalScore.HasValue &&
        enrollment.FinalScore >= enrollment.Section.Course.PassingScore)
    .ToLookup(
        enrollment => (
            enrollment.StudentId,
            enrollment.Section.CourseId));

var q09 = db.EnrollmentList
    .Where(enrollment =>
        csStudents.Contains(enrollment.StudentId) &&
        enrollment.Section.Term.TermCode == "2026-SPRING")
    .SelectMany(enrollment =>
        enrollment.Section.Course.Prerequisites
            .Where(prerequisite =>
                !passedPrerequisites[
                    (enrollment.StudentId, prerequisite.PrerequisiteCourseId)]
                    .Any(passedEnrollment =>
                        passedEnrollment.FinalScore >= prerequisite.MinimumGradePercent))
            .Select(prerequisite => new
            {
                StudentNumber = enrollment.Student.StudentNumber,
                EnrolledCourse = enrollment.Section.Course.Code,
                MissingPrerequisite = prerequisite.PrerequisiteCourse.Code,
                MinimumGrade = prerequisite.MinimumGradePercent
            }))
    .OrderBy(result => result.StudentNumber)
    .ThenBy(result => result.EnrolledCourse);

Console.WriteLine("\n========== Q09 ==========");
foreach (var result in q09)
{
    Console.WriteLine(
        $"{result.StudentNumber} | {result.EnrolledCourse} | " +
        $"{result.MissingPrerequisite} | {result.MinimumGrade}");
}


// Q10 - REGISTRAR

var sectionsDictionary = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .ToDictionary(section => section.Id);

var q10 = sectionsDictionary.Values
    .Select(section => new
    {
        Section = section.SectionCode,
        CourseCode = section.Course.Code,
        Capacity = section.Capacity,
        Enrolled = section.Enrollments.Count(enrollment =>
            enrollment.EnrollmentStatus.CountsTowardCapacity)
    })
    .Where(section => section.Enrolled > section.Capacity)
    .Select(section => new
    {
        section.Section,
        section.CourseCode,
        section.Capacity,
        section.Enrolled,
        OverBy = section.Enrolled - section.Capacity
    })
    .OrderByDescending(section => section.OverBy);

Console.WriteLine("\n========== Q10 ==========");
foreach (var section in q10)
{
    Console.WriteLine(
        $"{section.Section} | {section.CourseCode} | " +
        $"{section.Capacity} | {section.Enrolled} | {section.OverBy}");
}



// Q11 - DEAN


var csDepartmentId = db.DepartmentList
    .Single(department => department.Code == "CS").Id;

var gradedCsEnrollments = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Term.TermCode == "2025-SPRING" &&
        enrollment.Section.Course.DepartmentId == csDepartmentId &&
        enrollment.FinalGrade != null)
    .ToList();

var q11 = gradedCsEnrollments
    .CountBy(enrollment => enrollment.FinalGrade!)
    .Select(result => new
    {
        Grade = result.Key,
        Students = result.Value,
        Percent = result.Value * 100.0 / gradedCsEnrollments.Count
    })
    .OrderByDescending(result => result.Grade);

Console.WriteLine("\n========== Q11 ==========");
foreach (var result in q11)
{
    Console.WriteLine(
        $"{result.Grade} | {result.Students} | {result.Percent:F1}%");
}


// Q12 - PROGRAM COORDINATOR

var q12 = db.ProgramList
    .Where(program => program.IsActive)
    .Select(program =>
    {
        var courses = db.ProgramCourseList
            .Where(programCourse =>
                programCourse.ProgramId == program.Id &&
                programCourse.IsRequired)
            .OrderBy(programCourse => programCourse.RecommendedTerm)
            .ThenBy(programCourse => programCourse.Course.Code)
            .Take(5)
            .Select(programCourse => programCourse.Course.Code);

        var studyPath = courses.Aggregate(
            (currentPath, nextCourse) => currentPath + " → " + nextCourse);

        return new
        {
            ProgramCode = program.Code,
            StudyPath = studyPath
        };
    });

Console.WriteLine("\n========== Q12 ==========");
foreach (var program in q12)
{
    Console.WriteLine($"{program.ProgramCode} | {program.StudyPath}");
}


// Q13 - SCHEDULER

var csSpringSections = db.SectionList
    .Where(section =>
        section.Term.TermCode == "2026-SPRING" &&
        section.Course.Department.Code == "CS")
    .GroupBy(section => new
    {
        section.CourseId,
        CourseCode = section.Course.Code
    })
    .Where(group => group.Count() > 1);

var q13 = csSpringSections
    .Select(group =>
    {
        var busiest = group.MaxBy(section => section.Enrollments.Count)!;
        var quietest = group.MinBy(section => section.Enrollments.Count)!;

        return new
        {
            group.Key.CourseCode,
            BusiestSection = busiest.SectionCode,
            BusiestStudents = busiest.Enrollments.Count,
            QuietestSection = quietest.SectionCode,
            QuietestStudents = quietest.Enrollments.Count
        };
    })
    .OrderBy(result => result.CourseCode);

Console.WriteLine("\n========== Q13 ==========");
foreach (var result in q13)
{
    Console.WriteLine(
        $"{result.CourseCode} | {result.BusiestSection} | " +
        $"{result.BusiestStudents} | {result.QuietestSection} | " +
        $"{result.QuietestStudents}");
}


// Q14 - EXAM OFFICE

var examStudents = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Course.Code == "CS101" &&
        enrollment.Section.Term.TermCode == "2026-SPRING" &&
        enrollment.EnrollmentStatus.Code == "ENROLLED")
    .Select(enrollment => enrollment.Student)
    .DistinctBy(student => student.Id)
    .OrderBy(student => student.User.LastName)
    .ThenBy(student => student.User.FirstName)
    .ToList();

var q14 = examStudents
    .Chunk(40)
    .Select((hallStudents, index) => new
    {
        Hall = index + 1,
        SeatsUsed = hallStudents.Length,
        FirstStudent = hallStudents.First().StudentNumber,
        LastStudent = hallStudents.Last().StudentNumber
    });

Console.WriteLine("\n========== Q14 ==========");
foreach (var hall in q14)
{
    Console.WriteLine(
        $"Hall {hall.Hall} | {hall.SeatsUsed} | " +
        $"{hall.FirstStudent} | {hall.LastStudent}");
}


// =====================================================
// Q15 - STUDENT AFFAIRS
// =====================================================

var rankedStudents = db.StudentList
    .Where(student => student.CurrentGpa.HasValue)
    .OrderByDescending(student => student.CurrentGpa)
    .ThenBy(student => student.StudentNumber)
    .Index()
    .Select(item => new
    {
        Rank = item.Index + 1,
        Student = item.Item
    })
    .ToList();

var q15 = rankedStudents
    .Skip(20)
    .Take(10);

Console.WriteLine("\n========== Q15 ==========");
foreach (var result in q15)
{
    Console.WriteLine(
        $"{result.Rank} | {result.Student.StudentNumber} | " +
        $"{result.Student.User.FirstName} {result.Student.User.LastName} | " +
        $"{result.Student.CurrentGpa:F2}");
}

var rank100 = rankedStudents.ElementAtOrDefault(99);

if (rank100 != null)
{
    Console.WriteLine(
        $"Rank 100 | {rank100.Student.StudentNumber} | " +
        $"{rank100.Student.User.FirstName} {rank100.Student.User.LastName} | " +
        $"{rank100.Student.CurrentGpa:F2}");
}


// Q16 - VICE PRESIDENT

var mostGradedCourse = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => enrollment.Section.CourseId)
    .MaxBy(group => group.Count());

if (mostGradedCourse != null)
{
    var course = db.CourseList
        .Single(course => course.Id == mostGradedCourse.Key);

    var termAverages = db.EnrollmentList
        .Where(enrollment =>
            enrollment.Section.CourseId == course.Id &&
            enrollment.FinalScore.HasValue)
        .GroupBy(enrollment => enrollment.Section.TermId)
        .Select(group => new
        {
            Term = group.First().Section.Term,
            AverageScore = group.Average(enrollment => enrollment.FinalScore!.Value)
        })
        .OrderBy(result => result.Term.StartDate)
        .TakeLast(4)
        .ToList();

    var previousAndCurrent = termAverages
        .Zip(
            termAverages.Skip(1),
            (previous, current) => new
            {
                CourseCode = course.Code,
                Term = current.Term.TermCode,
                AverageScore = current.AverageScore,
                Change = current.AverageScore - previous.AverageScore
            });

    Console.WriteLine("\n========== Q16 ==========");
    foreach (var result in previousAndCurrent)
    {
        Console.WriteLine(
            $"{result.CourseCode} | {result.Term} | " +
            $"{result.AverageScore:F2} | {result.Change:+0.00;-0.00;0.00}");
    }
}


// Q17 - COLLECTIONS

var walletStudentIds = db.PaymentList
    .Where(payment =>
        payment.PaymentMethod.Code == "WALLET" &&
        payment.Status == 1)
    .Select(payment => payment.Invoice.StudentId)
    .ToHashSet();

var q17 = db.StudentList
    .Where(student => walletStudentIds.Contains(student.Id))
    .Select(student => new
    {
        student.StudentNumber,
        StudentName = student.User.FirstName + " " + student.User.LastName,
        OpenInvoices = student.Invoices.Count(invoice =>
            invoice.TotalAmount > invoice.PaidAmount),
        Remaining = student.Invoices
            .Where(invoice => invoice.TotalAmount > invoice.PaidAmount)
            .Sum(invoice => invoice.TotalAmount - invoice.PaidAmount)
    })
    .Where(student => student.OpenInvoices > 0)
    .OrderByDescending(student => student.Remaining);

Console.WriteLine("\n========== Q17 ==========");
foreach (var student in q17)
{
    Console.WriteLine(
        $"{student.StudentNumber} | {student.StudentName} | " +
        $"{student.OpenInvoices} | {student.Remaining:N0}");
}


// Q18 - STUDENT SUCCESS OFFICER


var q18 = db.EnrollmentList
    .Where(enrollment =>
        enrollment.EnrollmentStatus.Code == "DROPPED" ||
        enrollment.EnrollmentStatus.Code == "WITHDRAWN")
    .OrderByDescending(enrollment => enrollment.EnrolledAtUtc)
    .DistinctBy(enrollment => new
    {
        enrollment.StudentId,
        enrollment.Section.CourseId
    })
    .Select(enrollment => new
    {
        enrollment.Student.StudentNumber,
        CourseCode = enrollment.Section.Course.Code,
        Status = enrollment.EnrollmentStatus.Name,
        EnrolledOn = enrollment.EnrolledAtUtc
    })
    .OrderByDescending(result => result.EnrolledOn);

Console.WriteLine("\n========== Q18 ==========");
foreach (var result in q18)
{
    Console.WriteLine(
        $"{result.StudentNumber} | {result.CourseCode} | " +
        $"{result.Status} | {result.EnrolledOn:yyyy-MM-dd}");
}


// Q19 - EXAM COMMITTEE

var q19 = db.AttemptAnswerList
    .Where(answer =>
        answer.SelectedChoiceId.HasValue &&
        answer.AssessmentAttempt.SubmittedAtUtc.HasValue)
    .GroupBy(answer => answer.QuestionId)
    .Select(group => new
    {
        Question = group.First().Question,
        Answers = group.Count(),
        Correct = group.Count(answer =>
            answer.SelectedChoice != null &&
            answer.SelectedChoice.IsCorrect)
    })
    .Where(result => result.Answers >= 50)
    .Select(result => new
    {
        QuestionId = result.Question.Id,
        Prompt = result.Question.Prompt.Length > 30
            ? result.Question.Prompt.Substring(0, 30)
            : result.Question.Prompt,
        result.Answers,
        CorrectPercent = result.Correct * 100.0 / result.Answers
    })
    .OrderBy(result => result.CorrectPercent)
    .Take(10);

Console.WriteLine("\n========== Q19 ==========");
foreach (var result in q19)
{
    Console.WriteLine(
        $"{result.QuestionId} | {result.Prompt} | " +
        $"{result.Answers} | {result.CorrectPercent:F1}%");
}



// Q20 - ACADEMIC ADVISOR


var q20 = db.ProgramList
    .Where(program => program.IsActive)
    .SelectMany(program =>
        program.Memberships
            .Where(membership => membership.IsActive && !membership.IsDeleted)
            .Select(membership => new
            {
                Program = program,
                Membership = membership
            }))
    .Where(item =>
    {
        var firstTermCourses = db.ProgramCourseList
            .Where(programCourse =>
                programCourse.ProgramId == item.Program.Id &&
                programCourse.IsRequired &&
                programCourse.RecommendedTerm == 1);

        return firstTermCourses.Any() &&
               firstTermCourses.All(programCourse =>
                   db.EnrollmentList.Any(enrollment =>
                       enrollment.StudentId == item.Membership.StudentId &&
                       enrollment.Section.CourseId == programCourse.CourseId &&
                       enrollment.FinalScore.HasValue &&
                       enrollment.FinalScore >= programCourse.Course.PassingScore));
    })
    .Select(item => new
    {
        ProgramCode = item.Program.Code,
        StudentNumber = item.Membership.Student.StudentNumber,
        StudentName = item.Membership.Student.User.FirstName + " " +
                      item.Membership.Student.User.LastName,
        FirstTermCourses = db.ProgramCourseList.Count(programCourse =>
            programCourse.ProgramId == item.Program.Id &&
            programCourse.IsRequired &&
            programCourse.RecommendedTerm == 1)
    })
    .OrderBy(result => result.ProgramCode)
    .ThenBy(result => result.StudentNumber);

Console.WriteLine("\n========== Q20 ==========");
foreach (var result in q20)
{
    Console.WriteLine(
        $"{result.ProgramCode} | {result.StudentNumber} | " +
        $"{result.StudentName} | {result.FirstTermCourses}");
}
