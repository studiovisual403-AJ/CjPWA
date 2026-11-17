using System.ComponentModel.DataAnnotations;

namespace SmartOrderSystem.ViewModels
{
    public class SecurityQuestionsSetupViewModel
    {
        [Required(ErrorMessage = "Choose a question.")]
        public string Question1 { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter an answer.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Answer must be 2 to 100 characters.")]
        public string Answer1 { get; set; } = string.Empty;

        [Required(ErrorMessage = "Choose a question.")]
        public string Question2 { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter an answer.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Answer must be 2 to 100 characters.")]
        public string Answer2 { get; set; } = string.Empty;

        [Required(ErrorMessage = "Choose a question.")]
        public string Question3 { get; set; } = string.Empty;

        [Required(ErrorMessage = "Enter an answer.")]
        [StringLength(100, MinimumLength = 2, ErrorMessage = "Answer must be 2 to 100 characters.")]
        public string Answer3 { get; set; } = string.Empty;
    }

    public class PendingRegistration
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string ContactNumber { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public bool ReceivePromotions { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}