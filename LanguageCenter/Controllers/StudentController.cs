using LanguageCenter.Models;
using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using System.Web.Mvc;

namespace LanguageCenter.Controllers
{
    public class StudentController : Controller
    {
        LanguageCenterDataContext db =
            new LanguageCenterDataContext(
            ConfigurationManager.ConnectionStrings["LanguageCenterConnectionString2"].ConnectionString);

        // ==================== PROFILE ====================

        public ActionResult Index()
        {
            var student = GetCurrentStudentViewModel();
            if (student == null) return RedirectToAction("Login", "Account");
            return View(student);
        }

        [HttpPost]
        public ActionResult UpdateProfile(string fullName, string phone, string address)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            if (string.IsNullOrWhiteSpace(fullName))
            {
                TempData["Error"] = "Full name is required.";
                return RedirectToAction("Index");
            }

            var user = db.UserAccounts.FirstOrDefault(x => x.UserId == student.UserId);
            if (user != null) user.FullName = fullName.Trim();

            student.Phone   = phone;
            student.Address = address;
            db.SubmitChanges();

            Session["FullName"] = fullName.Trim();
            TempData["Message"] = "Profile updated successfully.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public ActionResult ChangePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            var user = db.UserAccounts.FirstOrDefault(x => x.UserId == student.UserId);
            string currentHash = HashPassword(currentPassword);

            if (user == null || (user.PasswordHash != currentHash && user.PasswordHash != currentPassword))
            {
                TempData["Error"] = "Current password is incorrect.";
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                TempData["Error"] = "New password must be at least 6 characters.";
                return RedirectToAction("Index");
            }

            if (newPassword != confirmPassword)
            {
                TempData["Error"] = "New password and confirmation do not match.";
                return RedirectToAction("Index");
            }

            user.PasswordHash = HashPassword(newPassword);
            db.SubmitChanges();
            TempData["Message"] = "Password changed successfully.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public ActionResult UploadAvatar(HttpPostedFileBase avatar)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            if (avatar != null && avatar.ContentLength > 0)
            {
                string[] allowedExt = { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
                string extension = Path.GetExtension(avatar.FileName).ToLower();

                if (!Array.Exists(allowedExt, e => e == extension))
                {
                    TempData["Error"] = "Only image files (jpg, png, gif, webp) are allowed.";
                    return RedirectToAction("Index");
                }

                if (avatar.ContentLength > 5 * 1024 * 1024)
                {
                    TempData["Error"] = "Image size must be under 5MB.";
                    return RedirectToAction("Index");
                }

                string fileName = "student-" + student.StudentId + extension;
                string folder   = Server.MapPath("~/Content/images/");
                Directory.CreateDirectory(folder);
                avatar.SaveAs(Path.Combine(folder, fileName));

                student.Avatar = fileName;
                db.SubmitChanges();
                TempData["Message"] = "Avatar uploaded successfully.";
            }

            return RedirectToAction("Index");
        }

        // ==================== REGISTER CLASS ====================

        public ActionResult RegisterClass(int? classId, int? programId)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            var classes = db.Classes.Where(x => x.Status != "Inactive").AsQueryable();

            if (programId.HasValue)
                classes = classes.Where(x => x.ProgramId == programId.Value);

            ViewBag.SelectedClassId = classId;
            ViewBag.Programs = db.Programs.Where(x => x.ProgramStatus).OrderBy(x => x.ProgramName).ToList();
            ViewBag.SelectedProgramId = programId;
            return View(classes.OrderByDescending(x => x.StartDate).ToList());
        }

        [HttpPost]
        public ActionResult RegisterClass(int classId, string note)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            bool exists = db.Registrations.Any(x => x.StudentId == student.StudentId && x.ClassId == classId);
            if (exists)
            {
                TempData["Error"] = "You have already registered for this class.";
                return RedirectToAction("RegisterClass");
            }

            var classItem = db.Classes.FirstOrDefault(x => x.ClassId == classId);
            if (classItem == null)
            {
                TempData["Error"] = "Class not found.";
                return RedirectToAction("RegisterClass");
            }

            var registration = new Registration
            {
                StudentId        = student.StudentId,
                ClassId          = classId,
                RegistrationDate = DateTime.Now,
                Status           = "Pending",
                // AttendanceStatus = "Not Started" // run SQL migration first
            };

            db.Registrations.InsertOnSubmit(registration);
            db.SubmitChanges();

            // Tạo payment record với status Pending
            var payment = new Payment
            {
                RegistrationId = registration.RegistrationId,
                Amount         = classItem.Program != null ? classItem.Program.Fee : 0,
                PaymentStatus  = "Pending",
                PaymentMethod  = "Pending",
                PaymentDate    = null
            };
            db.Payments.InsertOnSubmit(payment);
            db.SubmitChanges();

            // Gửi email xác nhận đăng ký lớp
            try
            {
                var user = db.UserAccounts.FirstOrDefault(x => x.UserId == student.UserId);
                if (user != null)
                    SendClassRegistrationEmail(user.Email, user.FullName, classItem.ClassName,
                        classItem.StartDate, classItem.Room);
            }
            catch { }

            // Redirect sang trang confirmation
            return RedirectToAction("RegistrationConfirmation", new { id = registration.RegistrationId });
        }

        // Trang xác nhận đăng ký
        public ActionResult RegistrationConfirmation(int id)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            var registration = db.Registrations
                                 .FirstOrDefault(x => x.RegistrationId == id &&
                                                      x.StudentId == student.StudentId);
            if (registration == null) return HttpNotFound();

            return View(registration);
        }

        // ==================== MY CLASSES ====================

        public ActionResult MyClasses()
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            var registrations = db.Registrations
                                  .Where(x => x.StudentId == student.StudentId)
                                  .OrderByDescending(x => x.RegistrationDate)
                                  .ToList();
            return View(registrations);
        }

        // ==================== PAYMENTS ====================

        public ActionResult Payments()
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            var payments = db.Payments
                             .Where(x => x.Registration != null &&
                                         x.Registration.StudentId == student.StudentId)
                             .OrderByDescending(x => x.PaymentDate)
                             .ToList();
            return View(payments);
        }

        // ==================== PLACEMENT TEST ====================

        public ActionResult PlacementTests()
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            return View(db.PlacementTests
                          .Where(x => x.StudentId == student.StudentId)
                          .OrderByDescending(x => x.TestDate)
                          .ToList());
        }

        [HttpPost]
        public ActionResult PlacementTests(DateTime testDate, TimeSpan testTime, string suggestedLevel)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            if (testDate < DateTime.Today)
            {
                TempData["Error"] = "Test date must be in the future.";
                return RedirectToAction("PlacementTests");
            }

            var test = new PlacementTest
            {
                StudentId      = student.StudentId,
                TestDate       = testDate,
                TestTime       = testTime,
                SuggestedLevel = suggestedLevel,
                Status         = "Pending"
            };

            db.PlacementTests.InsertOnSubmit(test);
            db.SubmitChanges();

            TempData["Message"] = "Placement test registration submitted successfully.";
            return RedirectToAction("PlacementTests");
        }

        // ==================== CONSULTATION ====================

        public ActionResult Consultation()
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            return View(db.Consultations
                          .Where(x => x.StudentId == student.StudentId)
                          .OrderByDescending(x => x.CreatedDate)
                          .ToList());
        }

        [HttpPost]
        public ActionResult Consultation(string question, string contactInfo)
        {
            var student = GetCurrentStudent();
            if (student == null) return RedirectToAction("Login", "Account");

            if (string.IsNullOrWhiteSpace(question))
            {
                TempData["Error"] = "Please enter your question.";
                return RedirectToAction("Consultation");
            }

            var consultation = new Consultation
            {
                StudentId     = student.StudentId,
                Question      = question.Trim(),
                ContactInfo   = contactInfo,
                RequestStatus = "Pending",
                CreatedDate   = DateTime.Now
            };

            db.Consultations.InsertOnSubmit(consultation);
            db.SubmitChanges();

            TempData["Message"] = "Consultation request submitted.";
            return RedirectToAction("Consultation");
        }

        // ==================== EMAIL HELPERS ====================

        private void SendClassRegistrationEmail(string toEmail, string fullName,
            string className, DateTime? startDate, string room)
        {
            string smtpHost   = ConfigurationManager.AppSettings["SmtpHost"]   ?? "smtp.gmail.com";
            string smtpPort   = ConfigurationManager.AppSettings["SmtpPort"]   ?? "587";
            string smtpUser   = ConfigurationManager.AppSettings["SmtpUser"]   ?? "";
            string smtpPass   = ConfigurationManager.AppSettings["SmtpPass"]   ?? "";
            string fromEmail  = ConfigurationManager.AppSettings["FromEmail"]  ?? smtpUser;
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";

            if (string.IsNullOrWhiteSpace(smtpUser)) return;

            string startStr = startDate.HasValue ? startDate.Value.ToString("dd/MM/yyyy") : "TBD";

            var mail = new MailMessage
            {
                From       = new MailAddress(fromEmail, centerName),
                Subject    = $"[{centerName}] Class Registration Confirmation",
                IsBodyHtml = true,
                Body       = $@"
<div style='font-family:Arial,sans-serif;max-width:600px;margin:auto'>
  <h2 style='color:#1f2937'>Class Registration Received</h2>
  <p>Dear <strong>{fullName}</strong>,</p>
  <p>Your class registration has been successfully submitted and is pending confirmation.</p>
  <table style='width:100%;border-collapse:collapse;margin:20px 0'>
    <tr style='background:#f3f4f6'><td style='padding:10px;font-weight:bold'>Class</td><td style='padding:10px'>{className}</td></tr>
    <tr><td style='padding:10px;font-weight:bold'>Start Date</td><td style='padding:10px'>{startStr}</td></tr>
    <tr style='background:#f3f4f6'><td style='padding:10px;font-weight:bold'>Room</td><td style='padding:10px'>{room ?? "TBD"}</td></tr>
    <tr><td style='padding:10px;font-weight:bold'>Status</td><td style='padding:10px'><span style='color:#d97706'>Pending</span></td></tr>
  </table>
  <p>Please check your <strong>My Classes</strong> page for updates.</p>
  <hr/>
  <p style='color:#6b7280;font-size:12px'>{centerName} &mdash; {DateTime.Now.Year}</p>
</div>"
            };
            mail.To.Add(toEmail);

            using (var smtp = new SmtpClient(smtpHost, int.Parse(smtpPort)))
            {
                smtp.EnableSsl   = true;
                smtp.Credentials = new NetworkCredential(smtpUser, smtpPass);
                smtp.Send(mail);
            }
        }

        // ==================== PRIVATE UTILS ====================

        private Student GetCurrentStudent()
        {
            if (Session["UserId"] == null) return null;
            int userId = Convert.ToInt32(Session["UserId"]);
            return db.Students.FirstOrDefault(x => x.UserId == userId);
        }

        private StudentViewModel GetCurrentStudentViewModel()
        {
            if (Session["UserId"] == null) return null;
            int userId = Convert.ToInt32(Session["UserId"]);

            return (from s in db.Students
                    join u in db.UserAccounts on s.UserId equals u.UserId
                    where u.UserId == userId
                    select new StudentViewModel
                    {
                        UserId    = s.UserId,
                        StudentId = s.StudentId,
                        FullName  = u.FullName,
                        Email     = u.Email,
                        Phone     = s.Phone,
                        Address   = s.Address,
                        Avatar    = s.Avatar,
                        IsActive  = (bool)u.IsActive
                    }).FirstOrDefault();
        }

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
