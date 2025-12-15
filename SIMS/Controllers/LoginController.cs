using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers
{
    public class LoginController : Controller
    {
        private readonly UserService _userService;
        public LoginController(UserService service)
        {
            _userService = service; // Injected dependency
        }

        // Shows the login form
        [HttpGet]
        public IActionResult Index()
        {
            return View(); // Returns the login page
        }

        // Process login attempt
        [HttpPost]
        public async Task<IActionResult> Index(LoginViewModel model)
        {
            //check if data valid
            if (ModelState.IsValid)
            {
                var username = model.Username?.Trim() ?? string.Empty;
                var password = model.Password?.Trim() ?? string.Empty;

                //call userservice to verify
                var user = await _userService.LoginUserAsync(username, password);
                if (user == null)
                {
                    ViewData["InvalidAccount"] = "Account invalid";
                    return View(model);
                }

                //create claims user indentity information
                var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(ClaimTypes.Name, user.Username),
                    new Claim(ClaimTypes.Role, user.Role)
                };
                var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                //sign in user
                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
                return RedirectToAction("Index", "Dashboard");
            }
            return View(model);
        }

        [HttpPost]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            foreach (var cookie in Request.Cookies.Keys)
            {
                Response.Cookies.Delete(cookie);
            }
            return RedirectToAction("Index", "Login");
        }
    }
}
