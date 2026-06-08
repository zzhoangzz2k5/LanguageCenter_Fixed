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
    public class AccountController : Controller
    {
        LanguageCenterDataContext db =
            new LanguageCenterDataContext(
            ConfigurationManager.ConnectionStrings["LanguageCenterConnectionString2"].ConnectionString);

        // ==================== LOGIN ====================

        public ActionResult Login()
        {
            if (Session["UserId"] != null)
            {
                string role = Session["Role"]?.ToString();
                if (role == "Admin") return RedirectToAction("Index", "Admin");
                if (role == "Teacher") return RedirectToAction("Dashboard", "Teacher");
                return RedirectToAction("Index", "Student");
            }
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Login(string email, string password, bool rememberMe = false)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Please enter email and password.";
                return View();
            }

            var user = db.UserAccounts.FirstOrDefault(x => x.Email == email);

            if (user == null)
            {
                ViewBag.Error = "Email or password is incorrect.";
                return View();
            }

            if (user.IsActive != true)
            {
                ViewBag.Error = "Your account has been deactivated. Please contact admin.";
                return View();
            }

            string hashedPassword = HashPassword(password);
            bool passwordOk = (user.PasswordHash == hashedPassword || user.PasswordHash == password);

            if (!passwordOk)
            {
                ViewBag.Error = "Email or password is incorrect.";
                return View();
            }

            if (user.Role == "Pending" || user.Role == "PendingTeacher")
            {
                ViewBag.Error = "Your account is waiting for admin approval.";
                return View();
            }

            Session["UserId"]   = user.UserId;
            Session["FullName"] = user.FullName;
            Session["Role"]     = user.Role;

            if (rememberMe)
            {
                Response.Cookies["RememberEmail"].Value   = user.Email;
                Response.Cookies["RememberEmail"].Expires = DateTime.Now.AddDays(14);
            }

            if (user.Role == "Admin")   return RedirectToAction("Index", "Admin");
            if (user.Role == "Teacher") return RedirectToAction("Dashboard", "Teacher");
            return RedirectToAction("Index", "Student");
        }

        // ==================== LOGOUT ====================

        public ActionResult Logout()
        {
            Session.Clear();
            return RedirectToAction("Login");
        }

        // ==================== REGISTER ====================

        public ActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Register(string fullname, string email, string password, string confirmPassword)
        {
            if (string.IsNullOrWhiteSpace(fullname) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Message = "Please enter all required information.";
                return View();
            }

            if (password != confirmPassword)
            {
                ViewBag.Message = "Password confirmation does not match.";
                return View();
            }

            if (password.Length < 6)
            {
                ViewBag.Message = "Password must be at least 6 characters.";
                return View();
            }

            if (!IsValidEmail(email))
            {
                ViewBag.Message = "Invalid email format.";
                return View();
            }

            if (db.UserAccounts.Any(x => x.Email == email))
            {
                ViewBag.Message = "Email already exists.";
                return View();
            }

            var user = new UserAccount
            {
                FullName    = fullname.Trim(),
                Email       = email.Trim().ToLower(),
                PasswordHash = HashPassword(password),
                Role        = "Pending",
                IsActive    = true,
                CreatedDate = DateTime.Now
            };

            db.UserAccounts.InsertOnSubmit(user);
            db.SubmitChanges();

            // Gửi email xác nhận (nếu đã cấu hình SMTP)
            try { SendAccountVerificationEmail(user.Email, user.FullName); } catch { }

            ViewBag.Message = "Registration successful! Your request has been sent to admin for approval.";
            return View();
        }

        // ==================== FORGOT PASSWORD ====================

        public ActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ForgotPassword(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                ViewBag.Error = "Please enter your email address.";
                return View();
            }

            // Luôn hiện thông báo thành công để tránh email enumeration
            ViewBag.Success = "If this email is registered, a password reset link has been sent.";

            var user = db.UserAccounts.FirstOrDefault(x => x.Email == email.Trim().ToLower());
            if (user != null && user.IsActive == true)
            {
                // Gửi email hướng dẫn liên hệ admin (chưa có cột ResetToken)
                try { SendForgotPasswordEmail(user.Email, user.FullName); } catch { }
            }

            return View();
        }

        // ==================== EMAIL HELPERS ====================

        private void SendAccountVerificationEmail(string toEmail, string fullName)
        {
            string smtpUser = ConfigurationManager.AppSettings["SmtpUser"] ?? "";
            if (string.IsNullOrWhiteSpace(smtpUser)) return;

            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";
            SendEmail(toEmail, $"[{centerName}] Account Registration Received",
                $@"<p>Dear <strong>{fullName}</strong>,</p>
                   <p>Thank you for registering. Your account is <strong>pending admin approval</strong>.</p>
                   <p>You will receive another email once approved.</p>");
        }

        private void SendForgotPasswordEmail(string toEmail, string fullName)
        {
            string smtpUser = ConfigurationManager.AppSettings["SmtpUser"] ?? "";
            if (string.IsNullOrWhiteSpace(smtpUser)) return;

            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";
            SendEmail(toEmail, $"[{centerName}] Password Reset Request",
                $@"<p>Dear <strong>{fullName}</strong>,</p>
                   <p>We received a password reset request for your account.</p>
                   <p>Please contact the administrator to reset your password.</p>
                   <p>Email: <a href='mailto:admin@languagecenter.com'>admin@languagecenter.com</a></p>");
        }

        private void SendEmail(string toEmail, string subject, string bodyHtml)
        {
            string smtpHost   = ConfigurationManager.AppSettings["SmtpHost"]   ?? "smtp.gmail.com";
            string smtpPort   = ConfigurationManager.AppSettings["SmtpPort"]   ?? "587";
            string smtpUser   = ConfigurationManager.AppSettings["SmtpUser"]   ?? "";
            string smtpPass   = ConfigurationManager.AppSettings["SmtpPass"]   ?? "";
            string fromEmail  = ConfigurationManager.AppSettings["FromEmail"]  ?? smtpUser;
            string centerName = ConfigurationManager.AppSettings["CenterName"] ?? "Language Center";

            if (string.IsNullOrWhiteSpace(smtpUser)) return;

            var mail = new MailMessage
            {
                From       = new MailAddress(fromEmail, centerName),
                Subject    = subject,
                IsBodyHtml = true,
                Body       = $@"<div style='font-family:Arial,sans-serif;max-width:600px;margin:auto'>
                                {bodyHtml}
                                <hr/><p style='color:#6b7280;font-size:12px'>{centerName} &mdash; {DateTime.Now.Year}</p>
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

        // ==================== UTILS ====================

        private string HashPassword(string password)
        {
            if (password == null) password = "";
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
                return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
        }

        private bool IsValidEmail(string email)
        {
            try { var addr = new MailAddress(email); return addr.Address == email.Trim(); }
            catch { return false; }
        }
    }
}
