# Student Performance Predictor

Student Performance Predictor is a desktop application with a local teacher web cabinet for managing academic performance and exploring student-performance predictions.

## Main capabilities

- Academic years, study periods, groups and student membership.
- Disciplines, grading categories, assignment templates and teaching journals.
- Assignment submission attempts, grading, feedback and attendance tracking.
- Current academic-performance calculations and previous-period grade history.
- Expert-formula, SDCA and FastForest predictions.
- Prediction history, student reports and transparent study recommendations.
- Model laboratory with train/test evaluation, feature analysis, cross-validation, robustness checks and monitoring.

## Running the application

For the packaged Windows application, launch `StudentPerformancePredictor.exe`. In the standard local desktop configuration, the launcher starts the bundled teacher cabinet and opens it in the default browser. The local listener uses `http://127.0.0.1:5080`.

The following storage paths apply to the local desktop configuration. The README describes local launcher usage only.

The desktop and web parts use the same local SQLite database:

```text
%APPDATA%\StudentPerformancePredictor\students.db
```

The desktop ML model cache is stored under:

```text
%LOCALAPPDATA%\StudentPerformancePredictor\ModelCache\
```

The web prediction-model cache is stored separately under:

```text
%LOCALAPPDATA%\StudentPerformancePredictor\ModelCache-Web\
```

## Development and verification

The Windows Forms project targets .NET Framework 4.8. The teacher cabinet targets .NET 10.

Build the web project:

```powershell
dotnet restore WebApp/StudentPerformance.Web.csproj
dotnet build WebApp/StudentPerformance.Web.csproj --configuration Release
```

Run the automated regression tests:

```powershell
dotnet test tests/StudentPerformance.Web.Tests/StudentPerformance.Web.Tests.csproj --configuration Release
```

The GitHub Actions workflow builds the web application, runs the regression tests, builds the Windows Forms application and packages the self-contained Windows distribution.

## Data and model limitations

The current ML models are trained on a fixed synthetic dataset. Real student records are prediction inputs; they are not used to train these models. Metrics reported by the model laboratory therefore describe synthetic experiments and must not be interpreted as measured accuracy on real students.

Predictions are decision-support estimates. The displayed ±RMSE range is an indicative error range, not a confidence interval or a guarantee for an individual student.

Study recommendations are rule-based analytical hints. Their thresholds are not formal university regulations.
