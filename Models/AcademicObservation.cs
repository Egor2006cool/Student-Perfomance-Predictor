using Microsoft.ML.Data;

namespace StudentPerformancePredictor.Models
{
    /// <summary>
    /// One academic observation for one student and one study period.
    /// All input features must be known at the moment when the prediction is made.
    /// FinalGrade is the target value that becomes known after the study period ends.
    /// </summary>
    public class AcademicObservation
    {
        [LoadColumn(0)]
        public float AttendanceRate { get; set; } // 0..100 percent

        [LoadColumn(1)]
        public float CurrentAverageGrade { get; set; } // 0..10 grade scale

        [LoadColumn(2)]
        public float AssignmentCompletionRate { get; set; } // 0..100 percent

        [LoadColumn(3)]
        public float OnTimeCompletionRate { get; set; } // 0..100 percent

        [LoadColumn(4)]
        public float PreviousFinalGrade { get; set; } // 0..10; zero when unavailable

        // ML.NET numeric feature: 1 = previous grade is available, 0 = unavailable.
        [LoadColumn(5)]
        public float HasPreviousFinalGrade { get; set; }

        [ColumnName("Label")]
        [LoadColumn(6)]
        public float FinalGrade { get; set; } // 0..10; target value
    }

    /// <summary>
    /// Prediction output for an academic-performance regression model.
    /// </summary>
    public class AcademicPrediction
    {
        [ColumnName("Score")]
        public float PredictedFinalGrade { get; set; }
    }
}
