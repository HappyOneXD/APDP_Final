// ===================== StudentsController Explained =====================
// Mình đã thêm comment giải thích chi tiết từng phần trong code

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SIMS.DatabaseContext;
using SIMS.DatabaseContext.Entities;
using SIMS.Models;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace SIMS.Controllers
{
    public class StudentsController : Controller
    {
        private readonly SimDbContext _db;
        private const int MinPasswordLength = 6;
        private const string PasswordPattern = @"^(?=.*[A-Za-z])(?=.*\d).+$";

        public StudentsController(SimDbContext db)
        {
            _db = db;
        }

        // ====================== STUDENT VIEW THEIR OWN INFO =======================
        [Authorize(Roles = "Student")]
        public IActionResult Info()
        {
            // Lấy UserId từ token đăng nhập
            var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userIdClaim))
                return RedirectToAction("Login", "Account");

            int userId = int.Parse(userIdClaim);

            // Lấy student gắn với user
            var student = _db.Students
                .Include(s => s.User) // load thêm bảng User
                .FirstOrDefault(s => s.UserId == userId);

            return View(student);
        }

        // ====================== LIST STUDENTS (SEARCH) =======================
        [Authorize(Roles = "Admin, Faculty, Student")]
        public async Task<IActionResult> Index(string search)
        {
            // Query ban đầu gồm Students + User
            var studentsQuery = _db.Students.Include(s => s.User).AsQueryable();

            // Nếu có tìm kiếm
            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToLower();

                studentsQuery = studentsQuery.Where(s =>
                    s.FullName.ToLower().Contains(search) ||
                    s.Email.ToLower().Contains(search) ||
                    s.Class.ToLower().Contains(search)
                );
            }

            var students = await studentsQuery.ToListAsync();

            ViewBag.SearchTerm = search; // gửi lại text search ra view
            return View(students);
        }

        // ====================== ADD STUDENT (GET) =======================
        [Authorize(Roles = "Admin,Employee")]
        public IActionResult Add()
        {
            LoadClassesDropdown();
            return View(new StudentCreateViewModel()); // trả về form rỗng
        }

        // helper - load class dropdown values from Courses table
        private void LoadClassesDropdown(string? selected = null)
        {
            var classes = _db.Courses
                             .Where(c => !string.IsNullOrEmpty(c.Class))
                             .Select(c => c.Class.Trim())
                             .Distinct()
                             .OrderBy(c => c)
                             .ToList();

            ViewBag.Classes = classes.Select(c => new SelectListItem
            {
                Text = c,
                Value = c,
                Selected = selected != null && selected == c
            }).ToList();
        }

        // ====================== ADD STUDENT (POST) =======================
        [HttpPost]
        [Authorize(Roles = "Admin,Employee")]
        [ValidateAntiForgeryToken]
        public IActionResult Add(StudentCreateViewModel model)
        {
            // Standard model validation (DataAnnotations)
            if (!ModelState.IsValid)
            {
                LoadClassesDropdown(model.Class);
                // Return view with validation messages and keep input values
                return View(model);
            }

            // Server-side additional validation: DOB not in the future
            if (model.Dob.HasValue && model.Dob.Value.Date > DateTime.Today)
            {
                ModelState.AddModelError(nameof(model.Dob), "Date of birth cannot be in the future.");
                LoadClassesDropdown(model.Class);
                return View(model);
            }

            // Password pattern validation (letters + numbers)
            if (!Regex.IsMatch(model.Password, PasswordPattern))
            {
                ModelState.AddModelError(nameof(model.Password), "Password must contain at least one letter and one number.");
                LoadClassesDropdown(model.Class);
                return View(model);
            }

            // Username uniqueness check
            if (_db.Users.Any(u => u.Username == model.Username))
            {
                ModelState.AddModelError(nameof(model.Username), "Username already exists!");
                LoadClassesDropdown(model.Class);
                return View(model);
            }

            // Password length (redundant with MinLength but double-check)
            if (model.Password.Length < MinPasswordLength)
            {
                ModelState.AddModelError(nameof(model.Password), $"Password must be at least {MinPasswordLength} characters long.");
                LoadClassesDropdown(model.Class);
                return View(model);
            }

            // Create user (note: consider hashing password in real app)
            var newUser = new User
            {
                Username = model.Username,
                Email = model.Email,
                HashPassword = model.Password,
                Role = "Student",
                CreateAt = DateTime.Now
            };

            _db.Users.Add(newUser);
            _db.SaveChanges();

            // Create student record
            var student = new Student
            {
                FullName = model.FullName,
                Major = model.Major ?? string.Empty,
                Gender = model.Gender,
                Dob = model.Dob ?? DateTime.MinValue,
                GPA = model.GPA ?? 0,
                AcademicStanding = model.AcademicStanding,
                Class = model.Class,
                Email = model.Email,
                UserId = newUser.Id,
                CreateAt = DateTime.Now
            };

            _db.Students.Add(student);
            _db.SaveChanges();

            TempData["SuccessMessage"] = "Student created successfully!";
            return RedirectToAction("Index");
        }

        // ====================== EDIT STUDENT (GET) =======================
        [Authorize(Roles = "Admin")]
        public IActionResult Edit(int id)
        {
            // Lấy student cần sửa kèm user
            var student = _db.Students.Include(s => s.User)
                                      .FirstOrDefault(s => s.StudentId == id);

            if (student == null) return NotFound();
            return View(student);
        }

        // ====================== EDIT STUDENT (POST) =======================
        [HttpPost]
        [Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(Student student)
        {
            // Lấy thông tin cũ để update
            var existing = _db.Students.Find(student.StudentId);
            if (existing == null)
            {
                TempData["ErrorMessage"] = "Student not found!";
                return RedirectToAction("Index");
            }

            // Validate DOB
            if (student.Dob.Date > DateTime.Today)
            {
                TempData["ErrorMessage"] = "Date of birth cannot be in the future!";
                return RedirectToAction("Edit", new { id = student.StudentId });
            }

            // Cập nhật
            existing.FullName = student.FullName;
            existing.Email = student.Email;
            existing.Gender = student.Gender;
            existing.Major = student.Major;
            existing.Dob = student.Dob;
            existing.GPA = student.GPA;
            existing.AcademicStanding = student.AcademicStanding;
            existing.Class = student.Class;

            _db.SaveChanges();

            TempData["SuccessMessage"] = "Student updated successfully!";
            return RedirectToAction("Index");
        }

        // ====================== DELETE STUDENT =======================
        [Authorize(Roles = "Admin")]
        public IActionResult Delete(int id)
        {
            var student = _db.Students.Find(id);
            if (student == null) return NotFound();

            _db.Students.Remove(student);
            _db.SaveChanges();

            return RedirectToAction("Index");
        }
    }
}