using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SmartOrderSystem.Data;
using SmartOrderSystem.Helpers;
using SmartOrderSystem.Models;
using SmartOrderSystem.ViewModels;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using BCrypt.Net;

namespace SmartOrderSystem.Controllers
{
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true, Duration = 0)]
    public class AccountController : Controller
    {
        private const string ResetEmailKey = "ResetEmail";
        private const string ResetVerifiedAtKey = "ResetVerifiedAt";
        private const string PendingRegistrationKey = "PendingRegistration";
        private const int MaxResetAnswerAttempts = 5;

        private static readonly TimeSpan ResetAuthorizationLifetime = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan ResetAnswerLockoutDuration = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan PendingRegistrationLifetime = TimeSpan.FromMinutes(30);

        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public AccountController(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // ============================
        // LOGIN / LOGOUT
        // ============================
        [HttpGet]
        public IActionResult Login()
        {
            ViewBag.Title = "Customer Login";
            ViewBag.ShowRegister = true;
            ViewBag.ControllerName = "Account";
            return View("~/Views/Shared/_Login.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting("account-login")]
        public IActionResult Login(LoginView model)
        {
            if (!ModelState.IsValid)
            {
                if (IsAjaxRequest()) return AjaxValidationResult();
                ViewBag.Title = "Customer Login";
                ViewBag.ShowRegister = true;
                ViewBag.ControllerName = "Account";
                return View("~/Views/Shared/_Login.cshtml", model);
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == model.Email);
            var passwordValid = false;

            if (customer != null)
            {
                try
                {
                    passwordValid = BCrypt.Net.BCrypt.Verify(model.Password, customer.password_hash);
                }
                catch (ArgumentException)
                {
                    passwordValid = false;
                }
            }

            if (customer != null && passwordValid)
            {
                HttpContext.Session.SetString("CustomerUser", customer.email);
                HttpContext.Session.SetString("UserType", "Customer");
                if (IsAjaxRequest())
                    return Json(new { success = true, redirectUrl = Url.Action("Index", "Shop") });
                return RedirectToAction("Index", "Shop");
            }

            if (IsAjaxRequest())
            {
                ModelState.AddModelError(string.Empty, "The email or password is invalid.");
                return AjaxValidationResult("The email or password is invalid.");
            }

            ViewBag.Error = "The email or password is invalid.";
            ViewBag.Title = "Customer Login";
            ViewBag.ShowRegister = true;
            ViewBag.ControllerName = "Account";
            return View("~/Views/Shared/_Login.cshtml", model);
        }

        [HttpGet]
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login", "Account");
        }

        // ============================
        // FORGOT PASSWORD
        // ============================
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            ViewBag.ControllerName = "Account";
            return View(new ForgotPasswordViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                ViewBag.ControllerName = "Account";
                return View(model);
            }

            var email = model.Email.Trim();
            var customer = _context.Customers.FirstOrDefault(c => c.email == email);

            HttpContext.Session.Remove(ResetEmailKey);
            HttpContext.Session.Remove(ResetVerifiedAtKey);

            if (customer != null)
            {
                HttpContext.Session.SetString(ResetEmailKey, customer.email);
            }

            ViewBag.ResetRequestSubmitted = true;
            return View(model);
        }

        [HttpGet]
        public IActionResult SecurityQuestions()
        {
            var email = HttpContext.Session.GetString(ResetEmailKey);
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("ForgotPassword");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("ForgotPassword");
            }

            var userSecurityAnswer = _context.UserSecurityAnswers.FirstOrDefault(usa => usa.customer_id == customer.customer_id);
            if (userSecurityAnswer == null)
            {
                return RedirectToAction("ForgotPassword");
            }

            var model = new SecurityQuestionViewModel
            {
                Email = customer.email,
                Question1Text = userSecurityAnswer.question_1,
                Question2Text = userSecurityAnswer.question_2,
                Question3Text = userSecurityAnswer.question_3 ?? string.Empty
            };

            return View("VerifySecurityQuestion", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult VerifyAnswers(SecurityQuestionViewModel model)
        {
            var email = HttpContext.Session.GetString(ResetEmailKey);
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("ForgotPassword");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("ForgotPassword");
            }

            var userSecurityAnswer = _context.UserSecurityAnswers.FirstOrDefault(usa => usa.customer_id == customer.customer_id);
            if (userSecurityAnswer == null)
            {
                return RedirectToAction("ForgotPassword");
            }

            model.Email = customer.email;
            model.Question1Text = userSecurityAnswer.question_1;
            model.Question2Text = userSecurityAnswer.question_2;
            model.Question3Text = userSecurityAnswer.question_3 ?? string.Empty;

            if (!ModelState.IsValid)
            {
                return View("VerifySecurityQuestion", model);
            }

            if (customer.reset_answer_locked_until.HasValue && customer.reset_answer_locked_until > DateTime.UtcNow)
            {
                ModelState.AddModelError(string.Empty, "Too many incorrect attempts. Please try again later.");
                return View("VerifySecurityQuestion", model);
            }

            bool isAnswer1Correct;
            bool isAnswer2Correct;
            bool isAnswer3Correct;

            try
            {
                isAnswer1Correct = BCrypt.Net.BCrypt.Verify(NormalizeSecurityAnswer(model.Answer1), userSecurityAnswer.answer_1_hash);
                isAnswer2Correct = BCrypt.Net.BCrypt.Verify(NormalizeSecurityAnswer(model.Answer2), userSecurityAnswer.answer_2_hash);
                isAnswer3Correct = BCrypt.Net.BCrypt.Verify(NormalizeSecurityAnswer(model.Answer3), userSecurityAnswer.answer_3_hash);
            }
            catch (ArgumentException)
            {
                isAnswer1Correct = false;
                isAnswer2Correct = false;
                isAnswer3Correct = false;
            }

            if (isAnswer1Correct && isAnswer2Correct && isAnswer3Correct)
            {
                customer.reset_answer_failed_attempts = 0;
                customer.reset_answer_locked_until = null;
                _context.SaveChanges();

                HttpContext.Session.SetString(ResetVerifiedAtKey, DateTimeOffset.UtcNow.ToString("O"));
                return RedirectToAction("ResetPasswordForm");
            }

            customer.reset_answer_failed_attempts++;

            if (customer.reset_answer_failed_attempts >= MaxResetAnswerAttempts)
            {
                customer.reset_answer_failed_attempts = 0;
                customer.reset_answer_locked_until = DateTime.UtcNow.Add(ResetAnswerLockoutDuration);
                ModelState.AddModelError(string.Empty, "Too many incorrect attempts. Please try again later.");
            }
            else
            {
                ModelState.AddModelError(string.Empty, "One or more security answers are incorrect.");
            }

            _context.SaveChanges();
            return View("VerifySecurityQuestion", model);
        }

        [HttpGet]
        public IActionResult ResetPasswordForm()
        {
            var email = HttpContext.Session.GetString(ResetEmailKey);
            if (string.IsNullOrEmpty(email) || !IsResetAuthorizationValid())
            {
                ClearResetState();
                return RedirectToAction("ForgotPassword");
            }

            var model = new ResetPasswordViewModel { Email = email };
            return View("ResetPassword", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdatePassword(ResetPasswordViewModel model)
        {
            var email = HttpContext.Session.GetString(ResetEmailKey);
            if (string.IsNullOrEmpty(email) || !IsResetAuthorizationValid())
            {
                ClearResetState();
                return RedirectToAction("ForgotPassword");
            }

            model.Email = email;

            if (!ModelState.IsValid)
            {
                return View("ResetPassword", model);
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer != null)
            {
                customer.password_hash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
                _context.SaveChanges();

                ClearResetState();
                TempData["Success"] = "Password successfully reset! You can now log in.";
                return RedirectToAction("Login");
            }

            return RedirectToAction("ForgotPassword");
        }

        // ============================
        // REGISTER ACCOUNT
        // ============================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Register(string FullName, string Email, string ContactNumber, string Password, bool ReceivePromotions = false)
        {
            FullName = FullName?.Trim() ?? string.Empty;
            Email = Email?.Trim() ?? string.Empty;
            ContactNumber = ContactNumber?.Trim() ?? string.Empty;
            Password = Password?.Trim() ?? string.Empty;

            if (FullName.Length < 2 || FullName.Length > 100)
            {
                ModelState.AddModelError(string.Empty, "Full name must be between 2 and 100 characters.");
            }
            else if (!FullName.Contains(' ') ||
            !System.Text.RegularExpressions.Regex.IsMatch(FullName, @"^[\p{L}][\p{L} .'\-]*$"))
            {
                ModelState.AddModelError(string.Empty, "Enter your first and last name using letters only.");
            }

            if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(Email))
            {
                ModelState.AddModelError(string.Empty, "Enter a valid email address.");
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(ContactNumber, @"^\+639[0-9]{9}$"))
            {
                ModelState.AddModelError(string.Empty, "Enter a valid PH mobile number (+63 followed by 10 digits).");
            }

            if (Password.Length < 8 || !Password.Any(char.IsUpper) || !Password.Any(char.IsLower) || !Password.Any(char.IsDigit))
            {
                ModelState.AddModelError(string.Empty, "Password must be at least 8 characters and include uppercase, lowercase, and a number.");
            }

            if (!ModelState.IsValid)
            {
                if (IsAjaxRequest()) return AjaxValidationResult();
                return ReturnToRegister(FullName, Email, ContactNumber, ReceivePromotions);
            }

            if (_context.Customers.Any(c => c.email.Trim().ToLower() == Email.ToLower()))
            {
                ModelState.AddModelError(string.Empty, "Email is already registered.");
                if (IsAjaxRequest()) return AjaxValidationResult("Email is already registered.");
                return ReturnToRegister(FullName, Email, ContactNumber, ReceivePromotions);
            }

            var pending = new PendingRegistration
            {
                FullName = FullName,
                Email = Email,
                ContactNumber = ContactNumber,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password),
                ReceivePromotions = ReceivePromotions,
                CreatedAt = PhTime.Now
            };

            HttpContext.Session.SetString(PendingRegistrationKey, JsonSerializer.Serialize(pending));

            if (IsAjaxRequest())
                return Json(new { success = true, redirectUrl = Url.Action(nameof(SetupSecurityQuestions)) });

            return RedirectToAction(nameof(SetupSecurityQuestions));
        }

        // ============================
        // REGISTER QUESTION
        // ============================
        [HttpGet]
        public IActionResult SetupSecurityQuestions()
        {
            if (GetPendingRegistration() == null)
            {
                return BackToRegister("Your registration session expired. Please register again.");
            }

            return View(new SecurityQuestionsSetupViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SetupSecurityQuestions(SecurityQuestionsSetupViewModel model)
        {
            var pending = GetPendingRegistration();
            if (pending == null)
            {
                return BackToRegister("Your registration session expired. Please register again.");
            }

            var chosen = new[] { model.Question1, model.Question2, model.Question3 };

            if (chosen.Any(q => !SecurityQuestionBank.Questions.Contains(q)))
            {
                ModelState.AddModelError(string.Empty, "Please choose a valid question for each field.");
            }
            else if (chosen.Distinct().Count() != 3)
            {
                ModelState.AddModelError(string.Empty, "Each question can only be chosen once.");
            }

            if (!ModelState.IsValid)
            {
                if (IsAjaxRequest()) return AjaxValidationResult();
                return View(model);
            }

            if (_context.Customers.Any(c => c.email.Trim().ToLower() == pending.Email.ToLower()))
            {
                HttpContext.Session.Remove(PendingRegistrationKey);
                return BackToRegister("Email is already registered.");
            }

            using var tx = _context.Database.BeginTransaction();

            try
            {
                var newCustomer = new Customer
                {
                    full_name = pending.FullName,
                    email = pending.Email,
                    contact_number = pending.ContactNumber,
                    receive_promotions = pending.ReceivePromotions,
                    promo_consent_at = pending.ReceivePromotions ? PhTime.Now : null,
                    password_hash = pending.PasswordHash
                };

                _context.Customers.Add(newCustomer);
                _context.SaveChanges();

                _context.UserSecurityAnswers.Add(new UserSecurityAnswer
                {
                    customer_id = newCustomer.customer_id,
                    question_1 = model.Question1,
                    answer_1_hash = BCrypt.Net.BCrypt.HashPassword(NormalizeSecurityAnswer(model.Answer1)),
                    question_2 = model.Question2,
                    answer_2_hash = BCrypt.Net.BCrypt.HashPassword(NormalizeSecurityAnswer(model.Answer2)),
                    question_3 = model.Question3,
                    answer_3_hash = BCrypt.Net.BCrypt.HashPassword(NormalizeSecurityAnswer(model.Answer3))
                });

                _context.SaveChanges();
                tx.Commit();
            }
            catch (DbUpdateException)
            {
                tx.Rollback();
                ModelState.AddModelError(string.Empty, "Could not create your account. Please try again.");
                if (IsAjaxRequest()) return AjaxValidationResult("Could not create your account. Please try again.");
                return View(model);
            }

            HttpContext.Session.Remove(PendingRegistrationKey);
            TempData["Success"] = "Account successfully created! You can now log in.";
            if (IsAjaxRequest())
                return Json(new { success = true, redirectUrl = Url.Action("Login") });
            return RedirectToAction("Login");
        }

        // ============================
        // MY ACCOUNT
        // ============================
        [HttpGet]
        public IActionResult MyAccount()
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var model = new MyAccountViewModel
            {
                CustomerId = customer.customer_id,
                FullName = customer.full_name,
                Email = customer.email,
                ContactNumber = customer.contact_number,

                TotalOrders = _context.Orders.Count(o => o.customer_id == customer.customer_id),
                TotalReservations = _context.Reservations.Count(r => r.customer_id == customer.customer_id),
                SavedAddressesCount = _context.CustomerAddresses.Count(a => a.customer_id == customer.customer_id),

                RecentOrders = _context.Orders
                    .Where(o => o.customer_id == customer.customer_id)
                    .OrderByDescending(o => o.order_date)
                    .Take(5)
                    .Select(o => new RecentOrderItem
                    {
                        OrderNumber = "#CJ" + o.order_id.ToString("D6"),
                        OrderDate = o.order_date,
                        ItemsCount = o.OrderItems.Count(),
                        Total = o.total_amount,
                        Status = o.status
                    })
                    .ToList()
            };

            return View(model);
        }

        // ============================
        // ADDRESSES
        // ============================
        [HttpGet]
        public IActionResult MyAddresses(string? returnUrl = null)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var addresses = _context.CustomerAddresses
                .Where(a => a.customer_id == customer.customer_id)
                .OrderByDescending(a => a.is_default)
                .ThenByDescending(a => a.updated_at)
                .ToList();

            ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
            return View(addresses);
        }

        [HttpGet]
        public IActionResult AddAddress(string? returnUrl = null)
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("CustomerUser")))
            {
                return RedirectToAction("Login", "Account");
            }

            if (Url.IsLocalUrl(returnUrl))
            {
                return RedirectToAction(nameof(MyAddresses), new { returnUrl });
            }

            return RedirectToAction(nameof(MyAddresses));
        }

        // ADDRESS: GET single (for Edit modal, AJAX)
        [HttpGet]
        public IActionResult GetAddress(int id)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return Unauthorized();
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return Unauthorized();
            }

            var address = _context.CustomerAddresses
                .FirstOrDefault(a => a.address_id == id && a.customer_id == customer.customer_id);

            if (address == null)
            {
                return NotFound();
            }

            return Json(new
            {
                addressId = address.address_id,
                addressType = address.address_type,
                recipientName = address.recipient_name,
                contactNumber = address.contact_number,
                province = address.province,
                city = address.city,
                barangay = address.barangay,
                streetAddress = address.street_address,
                postalCode = address.postal_code,
                landmark = address.landmark
            });
        }

        // ADDRESS: Add / Edit (same form)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SaveAddress(AddressFormViewModel form)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!ModelState.IsValid)
            {
                if (IsAjaxRequest())
                    return BadRequest(new { message = "Please fill in all required address fields." });
                TempData["Error"] = "Please fill in all required address fields.";
                if (Url.IsLocalUrl(form.ReturnUrl))
                {
                    return Redirect(form.ReturnUrl);
                }
                return RedirectToAction("MyAddresses");
            }

            if (form.AddressId > 0)
            {
                var existing = _context.CustomerAddresses
                    .FirstOrDefault(a => a.address_id == form.AddressId && a.customer_id == customer.customer_id);

                if (existing == null)
                {
                    return NotFound();
                }

                existing.address_type = form.AddressType;
                existing.recipient_name = form.RecipientName;
                existing.contact_number = form.ContactNumber;
                existing.province = form.Province;
                existing.city = form.City;
                existing.barangay = form.Barangay;
                existing.street_address = form.StreetAddress;
                existing.postal_code = form.PostalCode;
                existing.landmark = form.Landmark;
                existing.updated_at = PhTime.Now;

                _context.SaveChanges();
                if (!IsAjaxRequest()) TempData["Success"] = "Address updated successfully!";
                if (Url.IsLocalUrl(form.ReturnUrl))
                {
                    UpdateCheckoutAddressState(existing);
                }
            }
            else
            {
                var hasAnyAddress = _context.CustomerAddresses.Any(a => a.customer_id == customer.customer_id);

                var address = new CustomerAddress
                {
                    customer_id = customer.customer_id,
                    address_type = form.AddressType,
                    recipient_name = form.RecipientName,
                    contact_number = form.ContactNumber,
                    province = form.Province,
                    city = form.City,
                    barangay = form.Barangay,
                    street_address = form.StreetAddress,
                    postal_code = form.PostalCode,
                    landmark = form.Landmark,
                    is_default = !hasAnyAddress,
                    created_at = PhTime.Now,
                    updated_at = PhTime.Now
                };

                _context.CustomerAddresses.Add(address);
                _context.SaveChanges();
                if (!IsAjaxRequest()) TempData["Success"] = "Address added successfully!";
                if (Url.IsLocalUrl(form.ReturnUrl))
                {
                    UpdateCheckoutAddressState(address);
                }
            }

            if (Url.IsLocalUrl(form.ReturnUrl))
            {
                return Redirect(form.ReturnUrl);
            }

            if (IsAjaxRequest())
                return AddressListPartial(customer.customer_id);

            return RedirectToAction("MyAddresses");
        }

        // ADDRESS: Delete
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteAddress(int id)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var address = _context.CustomerAddresses
                .FirstOrDefault(a => a.address_id == id && a.customer_id == customer.customer_id);

            if (address == null)
            {
                return NotFound();
            }

            var wasDefault = address.is_default;

            try
            {
                _context.CustomerAddresses.Remove(address);
                _context.SaveChanges();
            }
            catch (DbUpdateException)
            {
                if (IsAjaxRequest())
                    return BadRequest(new { message = "This address can't be deleted because it's linked to an existing order." });
                TempData["Error"] = "This address can't be deleted because it's linked to an existing order.";
                return RedirectToAction("MyAddresses");
            }

            if (wasDefault)
            {
                var next = _context.CustomerAddresses
                    .Where(a => a.customer_id == customer.customer_id)
                    .OrderByDescending(a => a.updated_at)
                    .FirstOrDefault();

                if (next != null)
                {
                    next.is_default = true;
                    _context.SaveChanges();
                }
            }

            if (!IsAjaxRequest()) TempData["Success"] = "Address deleted successfully!";
            if (IsAjaxRequest())
                return AddressListPartial(customer.customer_id);
            return RedirectToAction("MyAddresses");
        }

        // ADDRESS: Set as Default
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SetDefaultAddress(int id)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var addresses = _context.CustomerAddresses
                .Where(a => a.customer_id == customer.customer_id)
                .ToList();

            var target = addresses.FirstOrDefault(a => a.address_id == id);
            if (target == null)
            {
                return NotFound();
            }

            foreach (var a in addresses)
            {
                a.is_default = (a.address_id == id);
            }

            _context.SaveChanges();
            if (!IsAjaxRequest()) TempData["Success"] = "Default address updated!";
            if (IsAjaxRequest())
                return AddressListPartial(customer.customer_id);
            return RedirectToAction("MyAddresses");
        }

        // ============================
        // EDIT PROFILE
        // ============================
        [AllowAnonymous]
        [HttpGet]
        public IActionResult Unsubscribe(int c, string? t)
        {
            var secret = _configuration["App:UnsubscribeSecret"];
            var customer = _context.Customers.FirstOrDefault(customer => customer.customer_id == c);

            if (customer == null ||
                string.IsNullOrEmpty(secret) ||
                !PromoUnsubscribeToken.Verify(c, t, secret))
            {
                ViewBag.LinkInvalid = true;
                return View("Unsubscribed");
            }

            customer.receive_promotions = false;
            customer.promo_consent_at = null;
            _context.SaveChanges();
            return View("Unsubscribed");
        }

        [HttpGet]
        public IActionResult EditProfile()
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var model = new EditProfileViewModel
            {
                CustomerId = customer.customer_id,
                FullName = customer.full_name,
                Email = customer.email,
                ContactNumber = customer.contact_number,
                ReceivePromotions = customer.receive_promotions
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EditProfile(EditProfileViewModel model)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            if (!ModelState.IsValid)
            {
                if (IsAjaxRequest()) return AjaxValidationResult();
                return View(model);
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            if (!string.Equals(customer.email, model.Email, StringComparison.OrdinalIgnoreCase)
                && _context.Customers.Any(c => c.email == model.Email))
            {
                ModelState.AddModelError(nameof(model.Email), "Email is already in use by another account.");
                if (IsAjaxRequest()) return AjaxValidationResult("Email is already in use by another account.");
                return View(model);
            }

            if (Request.Form.ContainsKey("ReceivePromotions"))
            {
                if (model.ReceivePromotions && !customer.receive_promotions)
                {
                    customer.promo_consent_at = PhTime.Now;
                }
                else if (!model.ReceivePromotions)
                {
                    customer.promo_consent_at = null;
                }

                customer.receive_promotions = model.ReceivePromotions;
            }

            customer.full_name = model.FullName;
            customer.email = model.Email;
            customer.contact_number = model.ContactNumber;
            _context.SaveChanges();

            HttpContext.Session.SetString("CustomerUser", customer.email);

            TempData["Success"] = "Profile updated successfully!";
            if (IsAjaxRequest())
                return Json(new { success = true, redirectUrl = Url.Action("MyAccount") });
            return RedirectToAction("MyAccount");
        }

        // ============================
        // CHANGE PASSWORD
        // ============================
        [HttpGet]
        public IActionResult ChangePassword()
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            return View(new ChangePasswordViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ChangePassword(ChangePasswordViewModel model)
        {
            var email = HttpContext.Session.GetString("CustomerUser");
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction("Login", "Account");
            }

            if (!ModelState.IsValid)
            {
                if (IsAjaxRequest()) return AjaxValidationResult();
                return View(model);
            }

            var customer = _context.Customers.FirstOrDefault(c => c.email == email);
            if (customer == null)
            {
                return RedirectToAction("Login", "Account");
            }

            bool currentPasswordValid;

            try
            {
                currentPasswordValid = BCrypt.Net.BCrypt.Verify(model.CurrentPassword, customer.password_hash);
            }
            catch (ArgumentException)
            {
                currentPasswordValid = false;
            }

            if (!currentPasswordValid)
            {
                ModelState.AddModelError(nameof(model.CurrentPassword), "Current password is incorrect.");
                if (IsAjaxRequest()) return AjaxValidationResult("Current password is incorrect.");
                return View(model);
            }

            customer.password_hash = BCrypt.Net.BCrypt.HashPassword(model.NewPassword);
            _context.SaveChanges();

            HttpContext.Session.Clear();
            TempData["Success"] = "Password changed successfully! Please log in again.";
            if (IsAjaxRequest())
                return Json(new { success = true, redirectUrl = Url.Action("Login") });
            return RedirectToAction("Login");
        }

        // ============================
        // PRIVATE HELPERS
        // ============================
        private bool IsAjaxRequest()
            => string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase);

        private JsonResult AjaxValidationResult(string? message = null)
        {
            var errors = ModelState
                .Where(entry => entry.Value?.Errors.Count > 0)
                .ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value!.Errors
                        .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                            ? "The submitted value is invalid."
                            : error.ErrorMessage)
                        .ToArray());

            return Json(new
            {
                success = false,
                message = message ?? "Please correct the highlighted fields.",
                errors
            });
        }

        private PartialViewResult AddressListPartial(int customerId)
        {
            var addresses = _context.CustomerAddresses
                .Where(a => a.customer_id == customerId)
                .OrderByDescending(a => a.is_default)
                .ThenByDescending(a => a.updated_at)
                .ToList();

            return PartialView("_AddressList", addresses);
        }

        private void UpdateCheckoutAddressState(CustomerAddress address)
        {
            var json = HttpContext.Session.GetString("CheckoutState");
            if (string.IsNullOrEmpty(json))
            {
                return;
            }

            var state = JsonSerializer.Deserialize<CheckoutSessionState>(json);
            if (state == null)
            {
                return;
            }

            state.FullName = address.recipient_name;
            state.PhoneNumber = address.contact_number;
            state.SelectedAddressId = address.address_id;
            state.Province = address.province;
            state.City = address.city;
            state.Barangay = address.barangay;
            state.Street = address.street_address;
            state.Landmark = address.landmark;

            HttpContext.Session.SetString("CheckoutState", JsonSerializer.Serialize(state));
        }

        private bool IsResetAuthorizationValid()
        {
            var verifiedAt = HttpContext.Session.GetString(ResetVerifiedAtKey);

            return DateTimeOffset.TryParse(verifiedAt, out var timestamp)
                && DateTimeOffset.UtcNow - timestamp <= ResetAuthorizationLifetime;
        }

        private void ClearResetState()
        {
            HttpContext.Session.Remove(ResetEmailKey);
            HttpContext.Session.Remove(ResetVerifiedAtKey);
        }

        private static string NormalizeSecurityAnswer(string? answer)
            => (answer ?? string.Empty).Trim().ToLowerInvariant();

        private PendingRegistration? GetPendingRegistration()
        {
            var json = HttpContext.Session.GetString(PendingRegistrationKey);
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            var pending = JsonSerializer.Deserialize<PendingRegistration>(json);
            if (pending == null || PhTime.Now - pending.CreatedAt > PendingRegistrationLifetime)
            {
                HttpContext.Session.Remove(PendingRegistrationKey);
                return null;
            }

            return pending;
        }

        private IActionResult ReturnToRegister(string fullName = "", string email = "", string contactNumber = "", bool receivePromotions = false)
        {
            ViewBag.Title = "Customer Login";
            ViewBag.ShowRegister = true;
            ViewBag.ControllerName = "Account";
            ViewBag.OpenRegister = true;
            ViewBag.RegFullName = fullName;
            ViewBag.RegEmail = email;
            ViewBag.RegContactNumber = contactNumber;
            ViewBag.RegReceivePromotions = receivePromotions;

            return View("~/Views/Shared/_Login.cshtml");
        }

        private IActionResult BackToRegister(string message)
        {
            ModelState.AddModelError(string.Empty, message);
            return ReturnToRegister();
        }
    }
}