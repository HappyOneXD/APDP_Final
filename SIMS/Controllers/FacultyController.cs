using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SIMS.DatabaseContext;
using SIMS.DatabaseContext.Entities;
using SIMS.Services;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace SIMS.Controllers
{
    public class FacultyController : Controller
    {
        private readonly FacultyService _facultyService; // Service xử lý business logic cho Faculty
        private readonly SimDbContext _db; // DbContext để thao tác với database
        private const int MinPasswordLength = 6;
        private const string PasswordPattern = @"^(?=.*[A-Za-z])(?=.*\d).+$";

        public FacultyController(FacultyService facultyService, SimDbContext db)
        {
            _facultyService = facultyService;
            _db = db;
        }

        // ======================= INDEX =======================
        [Authorize(Roles = "Admin, Faculty, Student, Employee")] // Chỉ các role này được xem danh sách
        public IActionResult Index(string? search)
        {
            // Lấy danh sách Faculty kèm User liên kết
            var faculties = _db.Faculties
                               .Include(f => f.User) // Join với bảng Users
                               .AsQueryable();

            // Nếu có text search
            if (!string.IsNullOrEmpty(search))
            {
                var term = search.ToLower();
                faculties = faculties.Where(f =>
                    f.FacultyName.ToLower().Contains(term) ||
                    f.Email.ToLower().Contains(term) ||
                    f.Department.ToLower().Contains(term) ||
                    // Tìm theo Username của User (kiểm tra null trước)
                    (f.User != null && f.User.Username.ToLower().Contains(term))
                );
            }

            ViewBag.SearchTerm = search;

            return View(faculties.ToList()); // Trả dữ liệu sang View
        }

        // ======================= ADD (GET) =======================
        [Authorize(Roles = "Admin, Employee")] // Chỉ admin được thêm Faculty
        [HttpGet]
        public IActionResult Add()
        {
            // Lấy danh sách Users có role Faculty để gán vào Faculty mới
            ViewBag.Users = new SelectList(_db.Users.Where(u => u.Role == "Faculty"), "Id", "Username");
            return View();
        }

        // ======================= ADD (POST) =======================
        [Authorize(Roles = "Admin, Employee")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Add([Bind("FacultyName,Email,Department,Phone,HireDate,UserId")] Faculty faculty,
                                string Username, string Password)
        {
            // Prepare Users list for redisplay on validation failure
            ViewBag.Users = new SelectList(_db.Users.Where(u => u.Role == "Faculty"), "Id", "Username");

            // Validate basic faculty fields
            if (string.IsNullOrEmpty(faculty.FacultyName) || string.IsNullOrEmpty(faculty.Email))
            {
                ModelState.AddModelError(string.Empty, "Faculty name and email are required.");
                ViewData["Username"] = Username;
                return View(faculty);
            }

            // If admin entered a Username (wants to assign/create a user)
            if (!string.IsNullOrEmpty(Username))
            {
                var existingUser = _db.Users.FirstOrDefault(u => u.Username == Username);
                if (existingUser != null)
                {
                    // If User exists => assign UserId
                    faculty.UserId = existingUser.Id;
                }
                else
                {
                    // Creating new user: Password required
                    if (string.IsNullOrEmpty(Password))
                    {
                        ModelState.AddModelError("Password", "Password is required for new user!");
                        ViewData["Username"] = Username;
                        return View(faculty);
                    }

                    // Password length check
                    if (Password.Length < MinPasswordLength)
                    {
                        ModelState.AddModelError("Password", $"Password must be at least {MinPasswordLength} characters long!");
                        ViewData["Username"] = Username;
                        return View(faculty);
                    }

                    // Password complexity check (letters + numbers)
                    if (!Regex.IsMatch(Password, PasswordPattern))
                    {
                        ModelState.AddModelError("Password", "Password must contain at least one letter and one number.");
                        ViewData["Username"] = Username;
                        return View(faculty);
                    }

                    // Username uniqueness double-check (concurrent)
                    if (_db.Users.Any(u => u.Username == Username))
                    {
                        ModelState.AddModelError("Username", "Username already exists!");
                        ViewData["Username"] = Username;
                        return View(faculty);
                    }

                    // Create new user (note: consider hashing the password)
                    var newUser = new User
                    {
                        Username = Username,
                        Email = faculty.Email,
                        Role = "Faculty",
                        CreateAt = DateTime.Now,
                        HashPassword = Password
                    };
                    _db.Users.Add(newUser);
                    _db.SaveChanges();

                    faculty.UserId = newUser.Id;
                }
            }

            // Save Faculty
            _db.Faculties.Add(faculty);
            _db.SaveChanges();

            TempData["SuccessMessage"] = $"Faculty '{faculty.FacultyName}' added successfully!";
            return RedirectToAction("Index");
        }

        // ======================= EDIT (GET) =======================
        [Authorize(Roles = "Admin")]
        [HttpGet]
        public IActionResult Edit(int id)
        {
            var faculty = _db.Faculties.Include(f => f.User).FirstOrDefault(f => f.FacultyId == id);
            if (faculty == null) return NotFound();

            // Gửi danh sách Users để admin có thể chọn gán
            ViewBag.Users = new SelectList(_db.Users.Where(u => u.Role == "Faculty"), "Id", "Username", faculty.UserId);

            return View(faculty);
        }

        // ======================= EDIT (POST) =======================
        [Authorize(Roles = "Admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Edit(int facultyId, string FacultyName, string Email, string Department, string Phone, DateTime? HireDate,
                                  string NewUserName, string NewUserPassword, int? UserId)
        {
            var faculty = _db.Faculties.Include(f => f.User).FirstOrDefault(f => f.FacultyId == facultyId);
            if (faculty == null) return NotFound();

            // Cập nhật thông tin cơ bản
            faculty.FacultyName = FacultyName;
            faculty.Email = Email;
            faculty.Department = Department;
            faculty.Phone = Phone;
            faculty.HireDate = HireDate;

            // Nếu admin nhập username mới => sửa hoặc tạo account
            if (!string.IsNullOrEmpty(NewUserName))
            {
                // Check username uniqueness (exclude current user id if exists)
                var userWithSameName = _db.Users.FirstOrDefault(u => u.Username == NewUserName && (faculty.User == null || u.Id != faculty.User.Id));
                if (userWithSameName != null)
                {
                    TempData["ErrorMessage"] = "Username already exists!";
                    ViewBag.Users = new SelectList(_db.Users.Where(u => u.Role == "Faculty"), "Id", "Username", faculty.UserId);
                    return View(faculty);
                }

                User user;
                if (faculty.User != null)
                {
                    // Đã có user => cập nhật thông tin
                    user = faculty.User;
                    user.Username = NewUserName;

                    if (!string.IsNullOrEmpty(NewUserPassword))
                    {
                        if (NewUserPassword.Length < MinPasswordLength)
                        {
                            TempData["ErrorMessage"] = $"Password must be at least {MinPasswordLength} characters long!";
                            ViewBag.Users = new SelectList(_db.Users.Where(u => u.Role == "Faculty"), "Id", "Username", faculty.UserId);
                            return View(faculty);
                        }
                        user.HashPassword = NewUserPassword;
                    }
                }
                else
                {
                    // Tạo user mới nếu faculty chưa có account
                    if (!string.IsNullOrEmpty(NewUserPassword) && NewUserPassword.Length < MinPasswordLength)
                    {
                        TempData["ErrorMessage"] = $"Password must be at least {MinPasswordLength} characters long!";
                        ViewBag.Users = new SelectList(_db.Users.Where(u => u.Role == "Faculty"), "Id", "Username", faculty.UserId);
                        return View(faculty);
                    }

                    user = new User
                    {
                        Username = NewUserName,
                        HashPassword = string.IsNullOrEmpty(NewUserPassword) ? "" : NewUserPassword,
                        Role = "Faculty",
                        CreateAt = DateTime.Now
                    };
                    _db.Users.Add(user);
                    _db.SaveChanges(); // Lưu để có Id
                }

                faculty.UserId = user.Id;
            }
            else if (UserId.HasValue)
            {
                // Nếu admin chọn user có sẵn từ dropdown
                faculty.UserId = UserId.Value;
            }

            _db.SaveChanges();

            TempData["SuccessMessage"] = $"Faculty '{faculty.FacultyName}' updated successfully!";
            return RedirectToAction("Index");
        }

        // ======================= DELETE =======================
        [Authorize(Roles = "Admin")]
        public IActionResult Delete(int id)
        {
            var faculty = _db.Faculties.Find(id);
            if (faculty == null) return NotFound();

            _db.Faculties.Remove(faculty);
            _db.SaveChanges();

            TempData["SuccessMessage"] = $"Faculty '{faculty.FacultyName}' deleted successfully!";
            return RedirectToAction("Index");
        }

        // ======================= ASSIGNED COURSES =======================
        [Authorize(Roles = "Admin, Faculty")]
        public async Task<IActionResult> AssignedCourses()
        {
            var userIdClaim = User.Claims.FirstOrDefault(c => c.Type == ClaimTypes.NameIdentifier);
            if (userIdClaim == null) return RedirectToAction("Index", "Login");

            if (!int.TryParse(userIdClaim.Value, out int userId))
                return RedirectToAction("Index", "Login");

            // Nếu Admin => xem toàn bộ
            if (User.IsInRole("Admin"))
            {
                var allCourses = await _db.Courses.ToListAsync();
                ViewBag.FacultyId = 0;
                return View(allCourses);
            }

            // Nếu Faculty => chỉ xem các course mình dạy
            var faculty = await _db.Faculties.FirstOrDefaultAsync(f => f.UserId == userId);
            if (faculty == null) return RedirectToAction("Index", "Login");

            var courses = await _db.Courses
                .Where(c => c.FacultyId == faculty.FacultyId)
                .ToListAsync();

            ViewBag.FacultyId = faculty.FacultyId;
            return View(courses);
        }

        // ======================= RECORD ATTENDANCE (GET) =======================
        [Authorize(Roles = "Admin, Faculty")]
        [HttpGet]
        public async Task<IActionResult> RecordAttendance(int courseId)
        {
            var userIdClaim = User.Claims.FirstOrDefault(c => c.Type == ClaimTypes.NameIdentifier);
            if (userIdClaim == null) return RedirectToAction("Index", "Login");

            if (!int.TryParse(userIdClaim.Value, out int userId))
                return RedirectToAction("Index", "Login");

            Faculty? faculty = await _db.Faculties.FirstOrDefaultAsync(f => f.UserId == userId);

            Course? course;

            // Nếu là Faculty → chỉ được thao tác trên course của mình
            if (User.IsInRole("Faculty"))
            {
                if (faculty == null) return RedirectToAction("Index", "Login");

                course = await _db.Courses.FirstOrDefaultAsync(
                    c => c.CourseId == courseId && c.FacultyId == faculty.FacultyId
                );

                if (course == null)
                    return RedirectToAction("AssignedCourses");
            }
            else
            {
                // Admin thì lấy course theo Id
                course = await _db.Courses.FirstOrDefaultAsync(c => c.CourseId == courseId);
                if (course == null)
                    return RedirectToAction("Index", "Courses");
            }

            // Lấy danh sách sinh viên trong lớp này
            var students = await _db.Enrollments
                .Where(e => e.CourseId == courseId)
                .Include(e => e.Student)
                .Select(e => e.Student)
                .ToListAsync();

            ViewBag.CourseName = course.CourseName;
            ViewBag.ClassName = course.Class;
            ViewBag.CourseId = course.CourseId;

            return View(students);
        }

        // ======================= RECORD ATTENDANCE (POST) =======================
        [Authorize(Roles = "Admin, Faculty")]
        [HttpPost]
        public async Task<IActionResult> RecordAttendanceSubmit(int courseId, DateTime date, List<int> presentStudentIds)
        {
            var userIdClaim = User.Claims.FirstOrDefault(c => c.Type == ClaimTypes.NameIdentifier);
            if (userIdClaim == null) return RedirectToAction("Index", "Login");

            if (!int.TryParse(userIdClaim.Value, out int userId))
                return RedirectToAction("Index", "Login");

            var faculty = await _db.Faculties.FirstOrDefaultAsync(f => f.UserId == userId);
            if (faculty == null) return RedirectToAction("Index", "Login");

            // Lấy danh sách sinh viên trong course
            var students = await _db.Enrollments
                .Where(e => e.CourseId == courseId)
                .Include(e => e.Student)
                .Select(e => e.Student)
                .ToListAsync();

            // Dictionary: StudentId -> có mặt hay không
            var attendanceDict = students.ToDictionary(
                s => s.StudentId,
                s => presentStudentIds != null && presentStudentIds.Contains(s.StudentId)
            );

            // Gọi service để lưu điểm danh (service sẽ xử lý business logic, tránh controller quá nặng)
            await _facultyService.RecordAttendance(faculty.FacultyId, courseId, date, attendanceDict);

            TempData["Success"] = "Attendance recorded successfully!";
            return RedirectToAction("AssignedCourses");
        }

        // ======================= MANAGE ACADEMIC RECORD =======================
        [Authorize(Roles = "Admin, Faculty")]
        public async Task<IActionResult> ManageAcademicRecord()
        {
            var students = await _facultyService.GetAllStudents();
            return View(students);
        }
    }
}