using System;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
using System.Configuration;
using LanguageCenter.Models;

namespace LanguageCenter.Controllers
{
    public class TeacherController : Controller
    {
        LanguageCenterDataContext db =
            new LanguageCenterDataContext(
            ConfigurationManager.ConnectionStrings["LanguageCenterConnectionString2"].ConnectionString);

        public ActionResult Index()
        {
            try
            {
                var teachers = db.UserAccounts.Where(x => x.Role == "Teacher" && x.IsActive == true).ToList();
                return View(teachers);
            }
            catch (Exception ex)
            {
                ViewBag.Error = "Error loading teachers: " + ex.Message;
                return View(new System.Collections.Generic.List<UserAccount>());
            }
        }

        public ActionResult Dashboard()
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                var classes = db.Classes.Where(x => x.TeacherId == teacher.TeacherId).ToList();
                ViewBag.TotalClasses  = classes.Count;
                ViewBag.TotalStudents = db.Registrations.Count(x => x.Class != null && x.Class.TeacherId == teacher.TeacherId);
                ViewBag.TeachingSchedule = classes.OrderBy(x => x.StartDate).Take(5).ToList();
                ViewBag.RecentActivities = db.Registrations
                    .Where(x => x.Class != null && x.Class.TeacherId == teacher.TeacherId)
                    .OrderByDescending(x => x.RegistrationDate).Take(5).ToList();
            }
            catch (Exception ex)
            {
                ViewBag.Error = "Error loading dashboard: " + ex.Message;
                ViewBag.TotalClasses  = 0;
                ViewBag.TotalStudents = 0;
                ViewBag.TeachingSchedule = new System.Collections.Generic.List<Class>();
                ViewBag.RecentActivities = new System.Collections.Generic.List<Registration>();
            }
            return View(teacher);
        }

        public ActionResult MyClasses()
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                return View(db.Classes.Where(x => x.TeacherId == teacher.TeacherId).OrderBy(x => x.StartDate).ToList());
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
                return View(new System.Collections.Generic.List<Class>());
            }
        }

        public ActionResult ClassStudents(int id)
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                var classItem = db.Classes.FirstOrDefault(x => x.ClassId == id && x.TeacherId == teacher.TeacherId);
                if (classItem == null) return HttpNotFound();

                ViewBag.ClassName = classItem.ClassName;
                ViewBag.ClassId   = id;
                return View(db.Registrations.Where(x => x.ClassId == id).OrderByDescending(x => x.RegistrationDate).ToList());
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
                return View(new System.Collections.Generic.List<Registration>());
            }
        }

        public ActionResult Materials(int? classId)
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                ViewBag.Classes = db.Classes.Where(x => x.TeacherId == teacher.TeacherId).OrderBy(x => x.ClassName).ToList();
                ViewBag.SelectedClassId = classId;

                string folder = Server.MapPath("~/Content/materials/");
                Directory.CreateDirectory(folder);

                string prefix = classId.HasValue ? "class-" + classId.Value + "-" : "";
                var files = Directory.GetFiles(folder)
                    .Where(x => string.IsNullOrEmpty(prefix) || Path.GetFileName(x).StartsWith(prefix))
                    .Select(f => new MaterialViewModel
                    {
                        FileName    = Path.GetFileName(f),
                        DisplayName = Path.GetFileName(f).Replace(prefix, ""),
                        FileSizeKB  = (int)(new FileInfo(f).Length / 1024),
                        UploadedAt  = System.IO.File.GetLastWriteTime(f)
                    })
                    .OrderByDescending(x => x.UploadedAt)
                    .ToList();

                return View(files);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
                ViewBag.Classes = new System.Collections.Generic.List<Class>();
                return View(new System.Collections.Generic.List<MaterialViewModel>());
            }
        }

        [HttpPost]
        public ActionResult UploadMaterial(int classId, HttpPostedFileBase document, string displayName)
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                bool ownsClass = db.Classes.Any(x => x.ClassId == classId && x.TeacherId == teacher.TeacherId);
                if (!ownsClass) return HttpNotFound();

                if (document == null || document.ContentLength == 0)
                {
                    TempData["Error"] = "Please select a file.";
                    return RedirectToAction("Materials", new { classId });
                }

                if (document.ContentLength > 20 * 1024 * 1024)
                {
                    TempData["Error"] = "File size must be under 20MB.";
                    return RedirectToAction("Materials", new { classId });
                }

                string folder   = Server.MapPath("~/Content/materials/");
                Directory.CreateDirectory(folder);

                string safeName = !string.IsNullOrWhiteSpace(displayName)
                    ? displayName.Trim().Replace(" ", "_") + Path.GetExtension(document.FileName)
                    : Path.GetFileName(document.FileName);

                string fileName = "class-" + classId + "-" + safeName;
                document.SaveAs(Path.Combine(folder, fileName));
                TempData["Message"] = "Material uploaded successfully.";
            }
            catch (Exception ex) { TempData["Error"] = "Upload error: " + ex.Message; }

            return RedirectToAction("Materials", new { classId });
        }

        [HttpPost]
        public ActionResult EditMaterial(string oldFileName, string newDisplayName, int? classId)
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                if (!string.IsNullOrEmpty(oldFileName) && !string.IsNullOrEmpty(newDisplayName))
                {
                    string folder   = Server.MapPath("~/Content/materials/");
                    string oldPath  = Path.Combine(folder, Path.GetFileName(oldFileName));
                    string prefix   = classId.HasValue ? "class-" + classId.Value + "-" : "";
                    string newSafe  = newDisplayName.Trim().Replace(" ", "_") + Path.GetExtension(oldFileName);
                    string newName  = prefix + newSafe;
                    string newPath  = Path.Combine(folder, newName);

                    if (System.IO.File.Exists(oldPath) && !System.IO.File.Exists(newPath))
                    {
                        System.IO.File.Move(oldPath, newPath);
                        TempData["Message"] = "Material renamed successfully.";
                    }
                    else if (System.IO.File.Exists(newPath))
                        TempData["Error"] = "A file with that name already exists.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Edit error: " + ex.Message; }

            return RedirectToAction("Materials", new { classId });
        }

        public ActionResult DeleteMaterial(string fileName, int? classId)
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                if (!string.IsNullOrEmpty(fileName))
                {
                    string safeName = Path.GetFileName(fileName);
                    string path     = Path.Combine(Server.MapPath("~/Content/materials/"), safeName);
                    if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                    TempData["Message"] = "Material deleted.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Delete error: " + ex.Message; }

            return RedirectToAction("Materials", new { classId });
        }

        public ActionResult PlacementResults()
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                return View(db.PlacementTests.OrderByDescending(x => x.TestDate).ToList());
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
                return View(new System.Collections.Generic.List<PlacementTest>());
            }
        }

        public ActionResult Feedback()
        {
            var teacher = GetCurrentTeacher();
            if (teacher == null) return RedirectToAction("Login", "Account");

            try
            {
                return View(db.Consultations.OrderByDescending(x => x.CreatedDate).ToList());
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
                return View(new System.Collections.Generic.List<Consultation>());
            }
        }

        public new ActionResult Profile()
        {
            if (Session["UserId"] == null) return RedirectToAction("Login", "Account");

            try
            {
                int userId = (int)Session["UserId"];
                return View(db.UserAccounts.FirstOrDefault(x => x.UserId == userId));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error: " + ex.Message;
                return View();
            }
        }

        [HttpPost]
        public ActionResult UploadPhoto(HttpPostedFileBase photo)
        {
            if (Session["UserId"] == null) return RedirectToAction("Login", "Account");

            try
            {
                int userId = (int)Session["UserId"];
                var user   = db.UserAccounts.FirstOrDefault(x => x.UserId == userId);

                if (photo != null && photo.ContentLength > 0)
                {
                    string[] allowedExt = { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
                    string ext = Path.GetExtension(photo.FileName).ToLower();
                    if (!Array.Exists(allowedExt, e => e == ext))
                    {
                        TempData["Error"] = "Only image files allowed.";
                        return RedirectToAction("Profile");
                    }

                    string fileName = "teacher-" + userId + ext;
                    string folder   = Server.MapPath("~/Content/images/");
                    Directory.CreateDirectory(folder);
                    photo.SaveAs(Path.Combine(folder, fileName));

                    if (user != null) user.Photo = fileName;
                    db.SubmitChanges();
                    TempData["Message"] = "Photo updated.";
                }
            }
            catch (Exception ex) { TempData["Error"] = "Upload error: " + ex.Message; }

            return RedirectToAction("Profile");
        }

        private Teacher GetCurrentTeacher()
        {
            if (Session["Role"]?.ToString() != "Teacher" || Session["UserId"] == null)
                return null;
            int userId = Convert.ToInt32(Session["UserId"]);
            return db.Teachers.FirstOrDefault(x => x.UserId == userId);
        }
    }
}
