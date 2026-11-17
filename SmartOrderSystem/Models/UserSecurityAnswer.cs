using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartOrderSystem.Models
{
    [Table("user_security_answers")]
    public class UserSecurityAnswer
    {
        [Key]
        public int Id { get; set; }
    
        public int customer_id { get; set; }

        [ForeignKey(nameof(customer_id))]
        public Customer? Customer { get; set; }

        [Required, MaxLength(255)]
        public string question_1 { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        [Column("answer_1_hash")]
        public string answer_1_hash { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        public string question_2 { get; set; } = string.Empty;

        [Required, MaxLength(255)]
        [Column("answer_2_hash")]
        public string answer_2_hash { get; set; } = string.Empty;

        [MaxLength(255)]
        [Column("question_3")]
        public string? question_3 { get; set; }

        [MaxLength(255)]
        [Column("answer_3_hash")]
        public string? answer_3_hash { get; set; }
    }
}