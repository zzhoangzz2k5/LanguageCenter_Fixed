using System;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Web.Mvc;
using System.Configuration;
using LanguageCenter.Models;

namespace LanguageCenter.Controllers
{
    public class AdminController : Controller
    {
        LanguageCenterDataContext db =
            new LanguageCenterDataContext(
            ConfigurationManager.ConnectionStrings["LanguageCenterConnectionString2"].ConnectionString);

        // ==================== DASHBOARD ====================

        public ActionResult Index()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");

            try
            {
                ViewBag.TotalPrograms = db.Programs.Count();
                ViewBag.TotalClasses = db.Classes.Count();
                ViewBag.TotalStudents = db.Students.Count();
                ViewBag.TotalTeachers = db.Teachers.Count();
                ViewBag.TotalRevenue = db.Payments
                    .Where(x => x.PaymentStatus == "Paid" || x.PaymentStatus == "Confirmed")
                    .Sum(x => x.Amount) ?? 0;
                ViewBag.TotalRegistrations = db.Registrations.Count();
                ViewBag.TotalPayments = db.Payments.Count();
                ViewBag.TotalPlacementTests = db.PlacementTests.Count();
                ViewBag.PendingTeachers = db.UserAccounts.Count(x => x.Role == "Pending" || x.Role == "PendingTeacher");
                ViewBag.TopClasses = db.Classes.OrderByDescending(x => x.Registrations.Count).Take(5).ToList();
                ViewBag.RecentPayments = db.Payments.OrderByDescending(x => x.PaymentDate).Take(5).ToList();

                // Revenue by month (last 6 months) for chart
                var sixMonthsAgo = DateTime.Now.AddMonths(-6);
                ViewBag.MonthlyRevenue = db.Payments
                    .Where(x => (x.PaymentStatus == "Paid" || x.PaymentStatus == "Confirmed")
                                && x.PaymentDate.HasValue && x.PaymentDate.Value >= sixMonthsAgo)
                    .GroupBy(x => new { x.PaymentDate.Value.Year, x.PaymentDate.Value.Month })
                    .Select(g => new MonthlyRevenueItem { Year = g.Key.Year, Month = g.Key.Month, Total = g.Sum(x => x.Amount) ?? 0 })
                    .OrderBy(x => x.Year).ThenBy(x => x.Month)
                    .ToList();

                // Student registration by month
                ViewBag.MonthlyRegistrations = db.Registrations
                    .Where(x => x.RegistrationDate.HasValue && x.RegistrationDate.Value >= sixMonthsAgo)
                    .GroupBy(x => new { x.RegistrationDate.Value.Year, x.RegistrationDate.Value.Month })
                    .Select(g => new MonthlyCountItem { Year = g.Key.Year, Month = g.Key.Month, Count = g.Count() })
                    .OrderBy(x => x.Year).ThenBy(x => x.Month)
                    .ToList();
            }
            catch (Exception ex)
            {
                ViewBag.Error = "Error loading dashboard: " + ex.Message;
            }

            Response.Cache.SetCacheability(System.Web.HttpCacheability.NoCache);
            Response.Cache.SetNoStore();
            return View();
        }

        // ==================== REGISTRATION REQUESTS ====================

        public ActionResult RegistrationRequests()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var requests = db.UserAccounts
                             .Where(x => x.Role == "Pending" || x.Role == "PendingTeacher")
                             .ToList();
            return View(requests);
        }

        public ActionResult ApproveAsStudent(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var user = db.UserAccounts.FirstOrDefault(x => x.UserId == id);
                if (user != null)
                {
                    user.Role = "Student";
                    if (!db.Students.Any(x => x.UserId == user.UserId))
                    {
                        db.Students.InsertOnSubmit(new Student { UserId = user.UserId });
                    }
                    db.SubmitChanges();
                    try { SendApprovalEmail(user.Email, user.FullName, "Student"); } catch { }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("RegistrationRequests");
        }

        public ActionResult ApproveAsTeacher(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var user = db.UserAccounts.FirstOrDefault(x => x.UserId == id);
                if (user != null)
                {
                    user.Role = "Teacher";
                    if (!db.Teachers.Any(x => x.UserId == user.UserId))
                    {
                        db.Teachers.InsertOnSubmit(new Teacher
                        {
                            UserId = user.UserId,
                            Specialty = "General",
                            ExperienceYears = 0
                        });
                    }
                    db.SubmitChanges();
                    try { SendApprovalEmail(user.Email, user.FullName, "Teacher"); } catch { }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("RegistrationRequests");
        }

        // ==================== STUDENTS ====================

        public ActionResult Students(string search)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var query = from s in db.Students
                            join u in db.UserAccounts on s.UserId equals u.UserId
                            select new StudentViewModel
                            {
                                UserId = s.UserId,
                                StudentId = s.StudentId,
                                FullName = u.FullName,
                                Email = u.Email,
                                Phone = s.Phone,
                                Address = s.Address,
                                Avatar = s.Avatar,
                                IsActive = (bool)u.IsActive
                            };

                if (!string.IsNullOrWhiteSpace(search))
                    query = query.Where(x => x.FullName.Contains(search) || x.Email.Contains(search));

                ViewBag.Search = search;
                return View(query.ToList());
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error loading students: " + ex.Message;
                return View(new System.Collections.Generic.List<StudentViewModel>());
            }
        }

        public ActionResult EditStudent(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var student = (from s in db.Students
                           join u in db.UserAccounts on s.UserId equals u.UserId
                           where s.StudentId == id
                           select new StudentViewModel
                           {
                               UserId = s.UserId,
                               StudentId = s.StudentId,
                               FullName = u.FullName,
                               Email = u.Email,
                               Phone = s.Phone,
                               Address = s.Address,
                               Avatar = s.Avatar,
                               IsActive = (bool)u.IsActive
                           }).FirstOrDefault();
            return View(student);
        }

        [HttpPost]
        public ActionResult EditStudent(int studentId, string fullName, string email, string phone, string address)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var student = db.Students.FirstOrDefault(x => x.StudentId == studentId);
                if (student != null)
                {
                    var user = db.UserAccounts.FirstOrDefault(x => x.UserId == student.UserId);
                    if (user != null) { user.FullName = fullName; user.Email = email; }
                    student.Phone = phone;
                    student.Address = address;
                    db.SubmitChanges();
                    TempData["Message"] = "Student updated successfully.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Students");
        }

        public ActionResult DeactivateStudent(int id) { SetStudentStatus(id, false); return RedirectToAction("Students"); }
        public ActionResult ActivateStudent(int id) { SetStudentStatus(id, true); return RedirectToAction("Students"); }

        // ==================== TEACHERS ====================

        public ActionResult Teachers(string search)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var query = from t in db.Teachers
                            join u in db.UserAccounts on t.UserId equals u.UserId
                            select new TeacherViewModel
                            {
                                TeacherId = t.TeacherId,
                                FullName = u.FullName,
                                Email = u.Email,
                                Specialty = t.Specialty,
                                ExperienceYears = t.ExperienceYears,
                                IsActive = (bool)u.IsActive
                            };

                if (!string.IsNullOrWhiteSpace(search))
                    query = query.Where(x => x.FullName.Contains(search) || x.Email.Contains(search));

                ViewBag.Search = search;
                return View(query.ToList());
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error loading teachers: " + ex.Message;
                return View(new System.Collections.Generic.List<TeacherViewModel>());
            }
        }

        public ActionResult CreateTeacher()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            return View();
        }

        [HttpPost]
        public ActionResult CreateTeacher(string fullName, string email, string password,
            string specialty, int? experienceYears)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                if (db.UserAccounts.Any(x => x.Email == email))
                {
                    TempData["Error"] = "Email already exists.";
                    return View();
                }

                var user = new UserAccount
                {
                    FullName = fullName,
                    Email = email,
                    PasswordHash = HashPassword(password),
                    Role = "Teacher",
                    IsActive = true,
                    CreatedDate = DateTime.Now
                };
                db.UserAccounts.InsertOnSubmit(user);
                db.SubmitChanges();

                db.Teachers.InsertOnSubmit(new Teacher
                {
                    UserId = user.UserId,
                    Specialty = specialty,
                    ExperienceYears = experienceYears ?? 0
                });
                db.SubmitChanges();

                try { SendWelcomeTeacherEmail(email, fullName, password); } catch { }
                TempData["Message"] = "Teacher created successfully.";
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Teachers");
        }

        public ActionResult EditTeacher(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var teacher = (from t in db.Teachers
                           join u in db.UserAccounts on t.UserId equals u.UserId
                           where t.TeacherId == id
                           select new TeacherViewModel
                           {
                               TeacherId = t.TeacherId,
                               FullName = u.FullName,
                               Email = u.Email,
                               Specialty = t.Specialty,
                               ExperienceYears = t.ExperienceYears,
                               IsActive = (bool)u.IsActive
                           }).FirstOrDefault();
            return View(teacher);
        }

        [HttpPost]
        public ActionResult EditTeacher(int teacherId, string fullName, string email,
            string specialty, int? experienceYears)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var teacher = db.Teachers.FirstOrDefault(x => x.TeacherId == teacherId);
                if (teacher != null)
                {
                    var user = db.UserAccounts.FirstOrDefault(x => x.UserId == teacher.UserId);
                    if (user != null) { user.FullName = fullName; user.Email = email; }
                    teacher.Specialty = specialty;
                    teacher.ExperienceYears = experienceYears;
                    db.SubmitChanges();
                    TempData["Message"] = "Teacher updated successfully.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Teachers");
        }

        public ActionResult DeactivateTeacher(int id) { SetTeacherStatus(id, false); return RedirectToAction("Teachers"); }
        public ActionResult ActivateTeacher(int id) { SetTeacherStatus(id, true); return RedirectToAction("Teachers"); }

        // ==================== PROGRAMS ====================

        public ActionResult Programs()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            return View(db.Programs.OrderBy(x => x.ProgramName).ToList());
        }

        public ActionResult CreateProgram() { if (!IsAdmin()) return RedirectToAction("Login", "Account"); return View(); }

        [HttpPost]
        public ActionResult CreateProgram(Program p)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try { db.Programs.InsertOnSubmit(p); db.SubmitChanges(); TempData["Message"] = "Program created."; }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Programs");
        }

        public ActionResult EditProgram(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            return View(db.Programs.FirstOrDefault(x => x.ProgramId == id));
        }

        [HttpPost]
        public ActionResult EditProgram(Program p)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var program = db.Programs.FirstOrDefault(x => x.ProgramId == p.ProgramId);
                if (program != null)
                {
                    program.ProgramName = p.ProgramName;
                    program.LevelName = p.LevelName;
                    program.DurationMonths = p.DurationMonths;
                    program.Fee = p.Fee;
                    program.Description = p.Description;
                    program.ProgramStatus = p.ProgramStatus;
                    db.SubmitChanges();
                    TempData["Message"] = "Program updated.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Programs");
        }

        public ActionResult DeleteProgram(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var program = db.Programs.FirstOrDefault(x => x.ProgramId == id);
                if (program != null)
                {
                    if (db.Classes.Any(x => x.ProgramId == id))
                    { program.ProgramStatus = false; db.SubmitChanges(); TempData["Error"] = "Program has classes — set to Inactive instead."; }
                    else
                    { db.Programs.DeleteOnSubmit(program); db.SubmitChanges(); TempData["Message"] = "Program deleted."; }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Programs");
        }

        public ActionResult ActivateProgram(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var program = db.Programs.FirstOrDefault(x => x.ProgramId == id);
                if (program != null) { program.ProgramStatus = true; db.SubmitChanges(); }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Programs");
        }

        // ==================== CLASSES ====================

        public ActionResult Classes(string search, string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var classes = db.Classes.AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
                classes = classes.Where(x => x.ClassName.Contains(search));
            if (!string.IsNullOrWhiteSpace(status))
                classes = classes.Where(x => x.Status == status);
            ViewBag.Search = search; ViewBag.Status = status;
            return View(classes.OrderByDescending(x => x.StartDate).ToList());
        }

        public ActionResult CreateClass()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            LoadClassDropdowns(); return View();
        }

        [HttpPost]
        public ActionResult CreateClass(LanguageCenter.Models.Class model)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try { db.Classes.InsertOnSubmit(model); db.SubmitChanges(); TempData["Message"] = "Class created."; }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; LoadClassDropdowns(); return View(model); }
            return RedirectToAction("Classes");
        }

        public ActionResult EditClass(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            LoadClassDropdowns();
            return View(db.Classes.FirstOrDefault(x => x.ClassId == id));
        }

        [HttpPost]
        public ActionResult EditClass(LanguageCenter.Models.Class model)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var classItem = db.Classes.FirstOrDefault(x => x.ClassId == model.ClassId);
                if (classItem != null)
                {
                    classItem.ProgramId = model.ProgramId; classItem.TeacherId = model.TeacherId;
                    classItem.ClassName = model.ClassName; classItem.Room = model.Room;
                    classItem.StartDate = model.StartDate; classItem.EndDate = model.EndDate;
                    classItem.Capacity = model.Capacity; classItem.Status = model.Status;
                    db.SubmitChanges(); TempData["Message"] = "Class updated.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Classes");
        }

        public ActionResult DeleteClass(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var classItem = db.Classes.FirstOrDefault(x => x.ClassId == id);
                if (classItem != null) { classItem.Status = "Inactive"; db.SubmitChanges(); }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Classes");
        }

        // ==================== REGISTRATIONS ====================

        public ActionResult Registrations(string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var regs = db.Registrations.AsQueryable();
            if (!string.IsNullOrWhiteSpace(status))
                regs = regs.Where(x => x.Status == status);
            ViewBag.Status = status;
            return View(regs.OrderByDescending(x => x.RegistrationDate).ToList());
        }

        public ActionResult UpdateRegistrationStatus(int id, string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var registration = db.Registrations.FirstOrDefault(x => x.RegistrationId == id);
                if (registration != null)
                {
                    registration.Status = status;
                    db.SubmitChanges();

                    // Gửi email thông báo khi xác nhận
                    if (status == "Confirmed" || status == "Cancelled")
                    {
                        try
                        {
                            var student = registration.Student;
                            if (student?.UserAccount != null)
                                SendRegistrationStatusEmail(student.UserAccount.Email,
                                    student.UserAccount.FullName,
                                    registration.Class?.ClassName, status);
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Registrations");
        }

        // ==================== PAYMENTS ====================

        public ActionResult Payments(string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            var payments = db.Payments.AsQueryable();
            if (!string.IsNullOrWhiteSpace(status))
                payments = payments.Where(x => x.PaymentStatus == status);
            ViewBag.Status = status;
            return View(payments.OrderByDescending(x => x.PaymentDate).ToList());
        }

        public ActionResult ConfirmPayment(int id)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var payment = db.Payments.FirstOrDefault(x => x.PaymentId == id);
                if (payment != null)
                {
                    payment.PaymentStatus = "Confirmed";
                    payment.PaymentDate = payment.PaymentDate ?? DateTime.Now;
                    db.SubmitChanges();

                    // Gửi email xác nhận thanh toán
                    try
                    {
                        var student = payment.Registration?.Student;
                        if (student?.UserAccount != null)
                            SendPaymentConfirmationEmail(
                                student.UserAccount.Email,
                                student.UserAccount.FullName,
                                payment.Registration?.Class?.ClassName,
                                payment.Amount,
                                payment.PaymentDate);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Payments");
        }

        public ActionResult UpdatePaymentStatus(int id, string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var payment = db.Payments.FirstOrDefault(x => x.PaymentId == id);
                if (payment != null)
                {
                    payment.PaymentStatus = status;
                    if (status == "Confirmed" || status == "Paid")
                        payment.PaymentDate = payment.PaymentDate ?? DateTime.Now;
                    db.SubmitChanges();
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("Payments");
        }

        // ==================== PLACEMENT TESTS ====================

        public ActionResult PlacementTests()
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            return View(db.PlacementTests.OrderByDescending(x => x.TestDate).ToList());
        }

        [HttpPost]
        public ActionResult CreatePlacementTest(int studentId, DateTime testDate,
            TimeSpan testTime, string suggestedLevel)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var test = new PlacementTest
                {
                    StudentId = studentId,
                    TestDate = testDate,
                    TestTime = testTime,
                    SuggestedLevel = suggestedLevel,
                    Status = "Scheduled"
                };
                db.PlacementTests.InsertOnSubmit(test);
                db.SubmitChanges();
                TempData["Message"] = "Placement test scheduled.";
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("PlacementTests");
        }

        public ActionResult UpdatePlacementResult(int id, int? resultScore,
            string suggestedLevel, string status)
        {
            if (!IsAdmin()) return RedirectToAction("Login", "Account");
            try
            {
                var test = db.PlacementTests.FirstOrDefault(x => x.PlacementTestId == id);
                if (test != null)
                {
                    test.ResultScore = resultScore;
                    test.SuggestedLevel = suggestedLevel;
                    test.Status = status;
                    db.SubmitChanges();
                    TempData["Message"] = "Result updated.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
            return RedirectToAction("PlacementTests");
        }

        // ==================== EMAIL HELPERS ====================

        private void SendApprovalEmail(string toEmail, string fullName, string role)
        {
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";
            SendEmail(toEmail, $"[{centerName}] Account Approved",
                $@"<p>Dear <strong>{fullName}</strong>,</p>
                   <p>Your account has been approved as a <strong>{role}</strong>. You can now log in.</p>");
        }

        private void SendWelcomeTeacherEmail(string toEmail, string fullName, string tempPassword)
        {
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";
            string baseUrl = ConfigurationManager.AppSettings["BaseUrl"] ?? "";
            SendEmail(toEmail, $"[{centerName}] Teacher Account Created",
                $@"<p>Dear <strong>{fullName}</strong>,</p>
                   <p>Your teacher account has been created. Here are your credentials:</p>
                   <p><strong>Email:</strong> {toEmail}<br/>
                   <strong>Password:</strong> {tempPassword}</p>
                   <p>Please login and change your password immediately.</p>");
        }

        private void SendRegistrationStatusEmail(string toEmail, string fullName,
            string className, string status)
        {
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";
            string statusText = status == "Confirmed" ? "confirmed ✓" : "cancelled ✗";
            string color = status == "Confirmed" ? "#16a34a" : "#dc2626";
            SendEmail(toEmail, $"[{centerName}] Registration {status}",
                $@"<p>Dear <strong>{fullName}</strong>,</p>
                   <p>Your registration for class <strong>{className}</strong> has been
                   <span style='color:{color}'>{statusText}</span>.</p>
                   <p>Please login to check your classes for more details.</p>");
        }

        private void SendPaymentConfirmationEmail(string toEmail, string fullName,
            string className, decimal? amount, DateTime? paymentDate)
        {
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";
            string amountStr = amount.HasValue ? string.Format("{0:N0} VND", amount.Value) : "N/A";
            string dateStr = paymentDate.HasValue ? paymentDate.Value.ToString("dd/MM/yyyy") : DateTime.Now.ToString("dd/MM/yyyy");

            SendEmail(toEmail, $"[{centerName}] Payment Confirmed",
                $@"<p>Dear <strong>{fullName}</strong>,</p>
                   <p>Your payment has been confirmed. Details:</p>
                   <table style='width:100%;border-collapse:collapse'>
                     <tr style='background:#f3f4f6'><td style='padding:8px;font-weight:bold'>Class</td><td style='padding:8px'>{className}</td></tr>
                     <tr><td style='padding:8px;font-weight:bold'>Amount</td><td style='padding:8px'>{amountStr}</td></tr>
                     <tr style='background:#f3f4f6'><td style='padding:8px;font-weight:bold'>Date</td><td style='padding:8px'>{dateStr}</td></tr>
                     <tr><td style='padding:8px;font-weight:bold'>Status</td><td style='padding:8px;color:#16a34a'><strong>Confirmed</strong></td></tr>
                   </table>
                   <p>Thank you for your payment!</p>");
        }

        private void SendEmail(string toEmail, string subject, string bodyHtml)
        {
            string smtpHost = ConfigurationManager.AppSettings["SmtpHost"] ?? "smtp.gmail.com";
            string smtpPort = ConfigurationManager.AppSettings["SmtpPort"] ?? "587";
            string smtpUser = ConfigurationManager.AppSettings["SmtpUser"] ?? "";
            string smtpPass = ConfigurationManager.AppSettings["SmtpPass"] ?? "";
            string fromEmail = ConfigurationManager.AppSettings["FromEmail"] ?? smtpUser;
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";

            if (string.IsNullOrWhiteSpace(smtpUser)) return;

            string fullBody = $@"
<div style='font-family:Arial,sans-serif;max-width:600px;margin:auto'>
  {bodyHtml}
  <hr/>
  <p style='color:#6b7280;font-size:12px'>{centerName} &mdash; {DateTime.Now.Year}</p>
</div>";

            var mail = new MailMessage
            {
                From = new MailAddress(fromEmail, centerName),
                Subject = subject,
                IsBodyHtml = true,
                Body = fullBody
            };
            mail.To.Add(toEmail);

            using (var smtp = new SmtpClient(smtpHost, int.Parse(smtpPort)))
            {
                smtp.EnableSsl = true;
                smtp.Credentials = new NetworkCredential(smtpUser, smtpPass);
                smtp.Send(mail);
            }
        }

        // ==================== PRIVATE UTILS ====================

        private void LoadClassDropdowns()
        {
            ViewBag.Programs = db.Programs.OrderBy(x => x.ProgramName).ToList();
            ViewBag.Teachers = db.Teachers.OrderBy(x => x.UserAccount.FullName).ToList();
        }

        private void SetStudentStatus(int id, bool isActive)
        {
            try
            {
                var student = db.Students.FirstOrDefault(x => x.StudentId == id);
                if (student != null)
                {
                    var user = db.UserAccounts.FirstOrDefault(x => x.UserId == student.UserId);
                    if (user != null) { user.IsActive = isActive; db.SubmitChanges(); }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
        }

        private void SetTeacherStatus(int id, bool isActive)
        {
            try
            {
                var teacher = db.Teachers.FirstOrDefault(x => x.TeacherId == id);
                if (teacher != null)
                {
                    var user = db.UserAccounts.FirstOrDefault(x => x.UserId == teacher.UserId);
                    if (user != null) { user.IsActive = isActive; db.SubmitChanges(); }
                }
            }
            catch (Exception ex) { TempData["Error"] = "Error: " + ex.Message; }
        }

        private bool IsAdmin() =>
            Session["Role"] != null && Session["Role"].ToString() == "Admin";

        private string HashPassword(string password)
        {
            if (password == null) password = "";
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
