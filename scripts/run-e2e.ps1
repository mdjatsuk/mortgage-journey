[CmdletBinding()]
param(
    [string]$BaseUrl = "http://localhost:5044",
    [switch]$StartApi,
    [switch]$LiveAi,
    [switch]$EncodingPreflightOnly,
    [switch]$RunDotNetTests,
    [ValidateRange(5, 300)]
    [int]$StartupTimeoutSeconds = 60
)

$ErrorActionPreference = "Stop"
$RepositoryRoot = Split-Path -Parent $PSScriptRoot
$ResultsDirectory = Join-Path $RepositoryRoot "test-results"
$ApiProject = Join-Path $RepositoryRoot "MortgageJourney.Api\MortgageJourney.Api.csproj"
$ApiAssembly = Join-Path $RepositoryRoot "MortgageJourney.Api\bin\Debug\net9.0\MortgageJourney.Api.dll"
$RunStamp = [DateTimeOffset]::UtcNow.ToString("yyyyMMdd-HHmmssfff")
$ApiStdout = Join-Path $ResultsDirectory "e2e-api-$RunStamp.stdout.log"
$ApiStderr = Join-Path $ResultsDirectory "e2e-api-$RunStamp.stderr.log"
$JsonReportPath = Join-Path $ResultsDirectory "e2e-report-$RunStamp.json"
$MarkdownReportPath = Join-Path $ResultsDirectory "e2e-report-$RunStamp.md"
$DocumentDiagnosticsPath = Join-Path $ResultsDirectory "e2e-document-diagnostics-$RunStamp.json"
$BaseUrl = $BaseUrl.TrimEnd("/")

Add-Type -AssemblyName System.Net.Http
$script:HttpClient = [System.Net.Http.HttpClient]::new()
$script:HttpClient.Timeout = [TimeSpan]::FromSeconds(90)
$script:Results = New-Object 'System.Collections.Generic.List[object]'
$script:StartedApiProcess = $null
$script:ApiReady = $false
$script:LiveKeyConfigured = $false
$script:DocumentDiagnostics = New-Object 'System.Collections.Generic.List[object]'

function Add-Result {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)]
        [ValidateSet("PASS", "FAIL", "SKIP", "NEEDS_REVIEW")]
        [string]$Status,
        [string]$Details = ""
    )

    $script:Results.Add([pscustomobject]@{
        Name = $Name
        Status = $Status
        Details = $Details
    })
}

function Get-ErrorCode {
    param($Response)

    if ($null -ne $Response -and $null -ne $Response.Data -and
        $Response.Data.PSObject.Properties.Name -contains "code") {
        return [string]$Response.Data.code
    }
    return ""
}

function Invoke-Api {
    param(
        [Parameter(Mandatory = $true)][string]$Method,
        [Parameter(Mandatory = $true)][string]$Path,
        [string]$Token,
        $Body,
        [System.Net.Http.HttpContent]$Content
    )

    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::new($Method),
        "$BaseUrl$Path")
    $response = $null
    try {
        if (-not [string]::IsNullOrWhiteSpace($Token)) {
            $request.Headers.Authorization =
                [System.Net.Http.Headers.AuthenticationHeaderValue]::new("Bearer", $Token)
        }
        if ($null -ne $Content) {
            $request.Content = $Content
        }
        elseif ($null -ne $Body) {
            $json = ConvertTo-Json -InputObject $Body -Depth 20 -Compress
            $request.Content = [System.Net.Http.StringContent]::new(
                $json,
                [System.Text.Encoding]::UTF8,
                "application/json")
        }

        $response = $script:HttpClient.SendAsync($request).GetAwaiter().GetResult()
        $raw = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $data = $null
        if (-not [string]::IsNullOrWhiteSpace($raw)) {
            try {
                $data = ConvertFrom-Json -InputObject $raw -ErrorAction Stop
            }
            catch {
                $data = $null
            }
        }
        return [pscustomobject]@{
            StatusCode = [int]$response.StatusCode
            Raw = $raw
            Data = $data
        }
    }
    finally {
        if ($null -ne $response) {
            $response.Dispose()
        }
        $request.Dispose()
    }
}

function Assert-Status {
    param(
        [Parameter(Mandatory = $true)]$Response,
        [Parameter(Mandatory = $true)][int[]]$Expected,
        [Parameter(Mandatory = $true)][string]$Operation
    )

    if ($Expected -notcontains $Response.StatusCode) {
        $code = Get-ErrorCode $Response
        $suffix = if ($code) { " (error code: $code)" } else { "" }
        throw "$Operation expected HTTP $($Expected -join ' or '), got $($Response.StatusCode)$suffix."
    }
}

function Start-MockLogin {
    param([Parameter(Mandatory = $true)][string]$UserId)

    $start = Invoke-Api -Method "POST" -Path "/api/auth/mock-smart-id/start" `
        -Body @{ userId = $UserId }
    Assert-Status $start @(200) "Mock authentication start"
    if ([string]::IsNullOrWhiteSpace([string]$start.Data.challengeId)) {
        throw "Mock authentication did not return a challenge ID."
    }

    $confirm = Invoke-Api -Method "POST" -Path "/api/auth/mock-smart-id/confirm" `
        -Body @{ challengeId = [string]$start.Data.challengeId }
    Assert-Status $confirm @(200) "Mock authentication confirmation"
    if ([string]::IsNullOrWhiteSpace([string]$confirm.Data.accessToken)) {
        throw "Mock authentication did not return an access token."
    }
    return [string]$confirm.Data.accessToken
}

function New-TxtContent {
    param([Parameter(Mandatory = $true)][string]$Text)

    $form = [System.Net.Http.MultipartFormDataContent]::new()
    $file = [System.Net.Http.ByteArrayContent]::new(
        [System.Text.Encoding]::UTF8.GetBytes($Text))
    $file.Headers.ContentType =
        [System.Net.Http.Headers.MediaTypeHeaderValue]::new("text/plain")
    $form.Add($file, "file", "synthetic-e2e.txt")
    return ,$form
}

function Assert-LiveFixtureEncoding {
    param(
        [Parameter(Mandatory = $true)][string]$SalaryCertificateText,
        [Parameter(Mandatory = $true)][string]$PayslipText,
        [Parameter(Mandatory = $true)][string]$SalaryCertificateLabel,
        [Parameter(Mandatory = $true)][string]$PayslipLabel
    )

    $requirements = @(
        [pscustomobject]@{
            Name = "PALGATÕEND salary certificate"
            Text = $SalaryCertificateText
            Label = $SalaryCertificateLabel
            RequiredCharacters = @([char]0x00D5, [char]0x00F6, [char]0x20AC)
        }
        [pscustomobject]@{
            Name = "PALGALEHT payslip"
            Text = $PayslipText
            Label = $PayslipLabel
            RequiredCharacters = @([char]0x00F6, [char]0x20AC)
        }
    )
    foreach ($requirement in $requirements) {
        foreach ($character in $requirement.RequiredCharacters) {
            if (-not $requirement.Text.Contains([string]$character)) {
                throw ("{0} encoding preflight failed for U+{1:X4}." `
                    -f $requirement.Name, [int]$character)
            }
        }
    }
    $values = @(
        $SalaryCertificateText,
        $PayslipText,
        $SalaryCertificateLabel,
        $PayslipLabel
    )
    foreach ($value in $values) {
        if ($value.Contains("Ã") -or $value.Contains("â‚¬") -or
            $value.Contains([char]0xFFFD)) {
            throw "Live fixture encoding preflight detected corrupted Unicode text."
        }
    }
}

function New-LiveDocumentFixtures {
    $estonianO = [char]0x00D5
    $estonianOWithDiaeresis = [char]0x00F6
    $estonianAWithDiaeresis = [char]0x00E4
    $estonianOWithTilde = [char]0x00F5
    $estonianCapitalUWithDiaeresis = [char]0x00DC
    $euro = [char]0x20AC
    $salaryCertificateLabel = "PALGAT" + $estonianO + "END salary certificate"
    $payslipLabel = "PALGALEHT payslip"
    $salaryCertificateText = @(
        ("PALGAT" + $estonianO + "END " + [char]0x2014 + " AINULT TESTANDMED")
        ("T" + $estonianOWithDiaeresis + "taja: Mark Test")
        ("T" + $estonianOWithDiaeresis + $estonianOWithDiaeresis + "andja: N" +
            $estonianAWithDiaeresis + "idisettev" + $estonianOWithTilde + "te O" +
            $estonianCapitalUWithDiaeresis)
        "Periood: september 2026"
        ("Netosissetulek: 2200 " + $euro + " kuus")
    ) -join [Environment]::NewLine
    $payslipText = @(
        ("PALGALEHT " + [char]0x2014 + " AINULT TESTANDMED")
        ("T" + $estonianOWithDiaeresis + "taja: Mark Test")
        ("T" + $estonianOWithDiaeresis + $estonianOWithDiaeresis + "andja: N" +
            $estonianAWithDiaeresis + "idisettev" + $estonianOWithTilde + "te O" +
            $estonianCapitalUWithDiaeresis)
        "Makseperiood: september 2026"
        ("Brutopalk: 3000 " + $euro)
        ("Kinnipeetud maksud: 800 " + $euro)
        ("V" + $estonianAWithDiaeresis + "ljamakstud netosissetulek: 2200 " + $euro + " kuus")
    ) -join [Environment]::NewLine
    [pscustomobject]@{
        SalaryCertificateLabel = $salaryCertificateLabel
        SalaryCertificateText = $salaryCertificateText
        PayslipLabel = $payslipLabel
        PayslipText = $payslipText
    }
}

function Get-BooleanProperty {
    param(
        $Object,
        [Parameter(Mandatory = $true)][string]$Name
    )

    if ($null -ne $Object -and
        $Object.PSObject.Properties.Name -contains $Name -and
        $null -ne $Object.$Name) {
        return [bool]$Object.$Name
    }
    return $false
}

function Get-StringProperty {
    param(
        $Object,
        [Parameter(Mandatory = $true)][string]$Name
    )

    if ($null -ne $Object -and
        $Object.PSObject.Properties.Name -contains $Name -and
        $null -ne $Object.$Name) {
        return [string]$Object.$Name
    }
    return ""
}

function Get-EvidenceValidation {
    param(
        $Field,
        [string]$Value
    )

    $evidencePresent = $null -ne $Field -and
        $Field.PSObject.Properties.Name -contains "sourceEvidence" -and
        -not [string]::IsNullOrWhiteSpace([string]$Field.sourceEvidence)
    $valuePresent = -not [string]::IsNullOrWhiteSpace($Value)
    $evidenceContainsValue = $false
    if ($evidencePresent -and $valuePresent) {
        $evidenceContainsValue = ([string]$Field.sourceEvidence).IndexOf(
            $Value,
            [StringComparison]::OrdinalIgnoreCase) -ge 0
    }

    [pscustomobject]@{
        sourceEvidencePresent = $evidencePresent
        extractedValuePresent = $valuePresent
        exactValueInReturnedEvidence = $evidenceContainsValue
        exactMatchValidationPassed = if ([bool]$Field.isReliable) {
            $true
        }
        elseif (-not $evidencePresent) {
            $false
        }
        else {
            $null
        }
        reliabilityFlag = [bool]$Field.isReliable
        validationCause = if (-not $evidencePresent) {
            "returned_source_evidence_missing"
        }
        elseif (-not $valuePresent) {
            "extracted_value_missing"
        }
        elseif (-not $evidenceContainsValue) {
            "returned_evidence_does_not_contain_extracted_value"
        }
        elseif (-not $Field.isReliable) {
            "reliability_false_cause_not_exposed_by_api"
        }
        else {
            "passed"
        }
    }
}

function Save-DocumentDiagnostic {
    param(
        [Parameter(Mandatory = $true)][string]$FixtureName,
        [Parameter(Mandatory = $true)]$Response,
        [string]$FailureMessage = ""
    )

    $data = $Response.Data
    $fields = if ($null -ne $data) { $data.extractedFields } else { $null }
    $employee = if ($null -ne $fields) { $fields.employeeName } else { $null }
    $employer = if ($null -ne $fields) { $fields.employerName } else { $null }
    $period = if ($null -ne $fields) { $fields.documentPeriod } else { $null }
    $income = if ($null -ne $fields) { $fields.netIncome } else { $null }
    $employeeValue = Get-StringProperty $employee "value"
    $incomeAmount = if ($null -ne $income) { $income.amount } else { $null }
    $incomeValue = if ($null -ne $incomeAmount) { [string]$incomeAmount } else { "" }

    $comparisonStatuses = @()
    if ($null -ne $data -and $null -ne $data.comparisonResults) {
        $comparisonStatuses = @($data.comparisonResults | ForEach-Object {
            [pscustomobject]@{
                fieldPath = [string]$_.fieldPath
                status = [string]$_.status
            }
        })
    }

    $warnings = @()
    if ($null -ne $data -and $null -ne $data.warnings) {
        $warnings = @($data.warnings | ForEach-Object { [string]$_ })
    }

    $diagnostic = [pscustomobject]@{
        fixture = $FixtureName
        generatedAtUtc = [DateTimeOffset]::UtcNow.ToString("o")
        httpStatus = [int]$Response.StatusCode
        errorCode = Get-ErrorCode $Response
        failure = $FailureMessage
        documentType = if ($null -ne $data) { [string]$data.documentType } else { $null }
        extractedFields = [pscustomobject]@{
            employeeName = $employeeValue
            employeeNameReliable = Get-BooleanProperty $employee "isReliable"
            employerName = Get-StringProperty $employer "value"
            employerNameReliable = Get-BooleanProperty $employer "isReliable"
            documentPeriod = Get-StringProperty $period "value"
            documentPeriodReliable = Get-BooleanProperty $period "isReliable"
            incomeAmount = $incomeAmount
            incomeCurrency = if ($null -ne $income) { [string]$income.currency } else { "" }
            incomePeriod = if ($null -ne $income) { [string]$income.period } else { "" }
            incomeReliable = Get-BooleanProperty $income "isReliable"
        }
        comparisonStatuses = $comparisonStatuses
        warnings = $warnings
        sourceEvidenceValidation = [pscustomobject]@{
            employeeName = Get-EvidenceValidation $employee $employeeValue
            employerName = Get-EvidenceValidation $employer (Get-StringProperty $employer "value")
            documentPeriod = Get-EvidenceValidation $period (Get-StringProperty $period "value")
            income = Get-EvidenceValidation $income $incomeValue
            note = "Evidence text is intentionally omitted. exactMatchValidationPassed is derived from the API reliability flag and returned evidence fields."
        }
    }

    $script:DocumentDiagnostics.Add($diagnostic) | Out-Null
}

function Invoke-LiveDocumentFixture {
    param(
        [Parameter(Mandatory = $true)][string]$FixtureName,
        [Parameter(Mandatory = $true)][string]$ExpectedDocumentType,
        [Parameter(Mandatory = $true)][string]$DocumentText,
        [Parameter(Mandatory = $true)][Guid]$ApplicationId,
        [Parameter(Mandatory = $true)][string]$Token
    )

    $analysis = $null
    try {
        $content = New-TxtContent $DocumentText
        try {
            $upload = Invoke-Api -Method "POST" `
                -Path "/api/applications/$ApplicationId/documents" `
                -Token $Token -Content $content
        }
        finally {
            $content.Dispose()
        }
        Assert-Status $upload @(201) "$FixtureName upload"
        $documentId = [string]$upload.Data.documentId
        $analysis = Invoke-Api -Method "POST" `
            -Path "/api/applications/$ApplicationId/documents/$documentId/analyze" `
            -Token $Token
        Assert-Status $analysis @(200) "$FixtureName analysis"

        $fields = $analysis.Data.extractedFields
        $employeeName = Get-StringProperty $fields.employeeName "value"
        $income = $fields.netIncome
        $identityComparison = @($analysis.Data.comparisonResults |
            Where-Object { $_.fieldPath -eq "personalInfo" } |
            Select-Object -First 1)
        $incomeComparison = @($analysis.Data.comparisonResults |
            Where-Object { $_.fieldPath -eq "employmentInfo.monthlyNetIncome" } |
            Select-Object -First 1)
        $actualIdentityStatus = if ($identityComparison.Count -gt 0) {
            [string]$identityComparison[0].status
        }
        else {
            "missing"
        }
        $actualIncomeStatus = if ($incomeComparison.Count -gt 0) {
            [string]$incomeComparison[0].status
        }
        else {
            "missing"
        }

        if ([string]$analysis.Data.documentType -ne $ExpectedDocumentType -or
            $employeeName -ne "Mark Test" -or
            [decimal]$income.amount -ne 2200 -or
            $income.currency -notin @("EUR", ([char]0x20AC).ToString()) -or
            $income.period -notin @("kuus", "monthly") -or
            -not $income.isReliable -or
            $identityComparison.Count -eq 0 -or
            $identityComparison[0].status -ne "match" -or
            $incomeComparison.Count -eq 0 -or
            $incomeComparison[0].status -ne "mismatch") {
            throw ("$FixtureName analysis was inconclusive or incorrect. " +
                "DocumentType='$($analysis.Data.documentType)'; Name='$employeeName'; " +
                "amount='$($income.amount)'; currency='$($income.currency)'; " +
                "period='$($income.period)'; reliable='$($income.isReliable)'; " +
                "identityStatus='$actualIdentityStatus'; incomeStatus='$actualIncomeStatus'.")
        }
        if ([string]$incomeComparison[0].applicationValue -ne "2500" -or
            [string]$incomeComparison[0].documentValue -ne "2200" -or
            $incomeComparison[0].explanation -notmatch "(?i)300" -or
            $incomeComparison[0].explanation -notmatch "(?i)(väiksem|vähem|lower)") {
            throw "$FixtureName comparison did not state application 2500 EUR, document 2200 EUR, and document-lower-by-300."
        }

        [pscustomobject]@{
            Succeeded = $true
            Analysis = $analysis
        }
    }
    catch {
        if ($null -ne $analysis) {
            Save-DocumentDiagnostic `
                -FixtureName $FixtureName `
                -Response $analysis `
                -FailureMessage $_.Exception.Message
        }
        else {
            $failureResponse = if ($null -ne $upload) { $upload } else {
                [pscustomobject]@{
                    StatusCode = 0
                    Data = $null
                }
            }
            Save-DocumentDiagnostic `
                -FixtureName $FixtureName `
                -Response $failureResponse `
                -FailureMessage $_.Exception.Message
        }
        Add-Result "Document extraction: $FixtureName" "FAIL" $_.Exception.Message
        [pscustomobject]@{
            Succeeded = $false
            Analysis = $analysis
        }
    }
}

function New-UnsupportedContent {
    $form = [System.Net.Http.MultipartFormDataContent]::new()
    $file = [System.Net.Http.ByteArrayContent]::new([byte[]]@(1, 2, 3))
    $file.Headers.ContentType =
        [System.Net.Http.Headers.MediaTypeHeaderValue]::new("application/octet-stream")
    $form.Add($file, "file", "unsupported-e2e.bin")
    return ,$form
}

function Test-ApiReady {
    try {
        $response = Invoke-Api -Method "GET" -Path "/openapi/v1.json"
        return $response.StatusCode -eq 200
    }
    catch {
        return $false
    }
}

function Test-PortOpen {
    $uri = [Uri]$BaseUrl
    $port = $uri.Port
    $client = [System.Net.Sockets.TcpClient]::new()
    try {
        $connect = $client.BeginConnect($uri.Host, $port, $null, $null)
        if (-not $connect.AsyncWaitHandle.WaitOne(350)) {
            return $false
        }
        $client.EndConnect($connect)
        return $true
    }
    catch {
        return $false
    }
    finally {
        $client.Close()
    }
}

function Start-LocalApi {
    if (-not (Test-Path $ApiAssembly)) {
        $build = Start-Process -FilePath "dotnet" `
            -ArgumentList @("build", $ApiProject, "--no-restore") `
            -WorkingDirectory $RepositoryRoot `
            -NoNewWindow -Wait -PassThru
        if ($build.ExitCode -ne 0 -or -not (Test-Path $ApiAssembly)) {
            throw "The API could not be built for the optional local start."
        }
    }

    if (Test-PortOpen) {
        throw "The configured port is accepting connections but the Development OpenAPI endpoint is unavailable. Refusing to start a second API process."
    }

    $previousEnvironment = $env:ASPNETCORE_ENVIRONMENT
    try {
        $env:ASPNETCORE_ENVIRONMENT = "Development"
        $arguments = "`"$ApiAssembly`" --urls `"$BaseUrl`""
        $script:StartedApiProcess = Start-Process -FilePath "dotnet" `
            -ArgumentList $arguments `
            -WorkingDirectory $RepositoryRoot `
            -WindowStyle Hidden `
            -RedirectStandardOutput $ApiStdout `
            -RedirectStandardError $ApiStderr `
            -PassThru
    }
    finally {
        if ($null -eq $previousEnvironment) {
            Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
        }
        else {
            $env:ASPNETCORE_ENVIRONMENT = $previousEnvironment
        }
    }
}

function Test-OpenAiKeyConfigured {
    if (-not [string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY) -or
        -not [string]::IsNullOrWhiteSpace($env:MortgageGuidance__ApiKey)) {
        return $true
    }

    foreach ($settingsName in @("appsettings.json", "appsettings.Development.json")) {
        $settingsPath = Join-Path (Split-Path -Parent $ApiProject) $settingsName
        if (Test-Path $settingsPath) {
            try {
                $settings = Get-Content -LiteralPath $settingsPath -Raw |
                    ConvertFrom-Json -ErrorAction Stop
                if ($null -ne $settings.MortgageGuidance -and
                    -not [string]::IsNullOrWhiteSpace(
                        [string]$settings.MortgageGuidance.ApiKey)) {
                    return $true
                }
            }
            catch {
                continue
            }
        }
    }

    $projectText = Get-Content -LiteralPath $ApiProject -Raw
    [xml]$projectXml = $projectText
    $secretsIdNode = $projectXml.SelectSingleNode(
        "//*[local-name()='UserSecretsId']")
    if ($null -ne $secretsIdNode -and
        -not [string]::IsNullOrWhiteSpace($secretsIdNode.InnerText)) {
        $secretsPath = Join-Path $env:APPDATA `
            ("Microsoft\UserSecrets\" + $secretsIdNode.InnerText + "\secrets.json")
        if (Test-Path $secretsPath) {
            try {
                $secrets = Get-Content -LiteralPath $secretsPath -Raw |
                    ConvertFrom-Json -ErrorAction Stop
                if ($null -ne $secrets.MortgageGuidance -and
                    -not [string]::IsNullOrWhiteSpace(
                        [string]$secrets.MortgageGuidance.ApiKey)) {
                    return $true
                }
                if (-not [string]::IsNullOrWhiteSpace(
                    [string]$secrets.'MortgageGuidance:ApiKey')) {
                    return $true
                }
            }
            catch {
                return $false
            }
        }
    }
    return $false
}

function Test-ContainsAmount {
    param(
        [Parameter(Mandatory = $true)][string]$Text,
        [Parameter(Mandatory = $true)][decimal]$Amount
    )

    $rounded = [decimal]::Round($Amount, 2)
    $wholeText = [decimal]::Truncate($rounded).ToString(
        [Globalization.CultureInfo]::InvariantCulture)
    $digits = $wholeText
    if ($digits.Length -le 3) {
        $integerPattern = [Regex]::Escape($digits)
    }
    else {
        $firstGroupLength = $digits.Length % 3
        if ($firstGroupLength -eq 0) {
            $firstGroupLength = 3
        }
        $firstGroup = [Regex]::Escape($digits.Substring(0, $firstGroupLength))
        $groups = $digits.Substring($firstGroupLength)
        $integerPattern = $firstGroup + "(?:[ .\u00A0\u202F]?\d{3})*"
    }
    $fraction = $rounded.ToString("0.##", [Globalization.CultureInfo]::InvariantCulture)
    $fractionPart = ""
    if ($fraction.Contains(".")) {
        $fractionalDigits = $fraction.Split(".")[1]
        if ($fractionalDigits.TrimEnd("0").Length -gt 0) {
            $fractionPart = "[,.]" + [Regex]::Escape($fractionalDigits)
        }
        else {
            $fractionPart = "(?:[,.]" + [Regex]::Escape($fractionalDigits) + ")?"
        }
    }
    $pattern = "(?<!\d)" + $integerPattern + $fractionPart + "(?!\d)"
    return [Regex]::IsMatch($Text, $pattern, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function Get-LiveAnswerStatus {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$Message,
        [Parameter(Mandatory = $true)][decimal[]]$RequiredAmounts,
        [string]$RequiredDirection,
        [string]$RequiredBank,
        [decimal]$ExpectedLowestPayment = 0
    )

    foreach ($amount in $RequiredAmounts) {
        if (-not (Test-ContainsAmount -Text $Message -Amount $amount)) {
            Add-Result $Name "FAIL" `
                "Expected backend-grounded amount $amount. Actual synthetic-data answer: $Message"
            return
        }
    }
    if ($RequiredDirection -eq "document-lower") {
        $hasLowerDirection = [Regex]::IsMatch(
            $Message,
            "(?i)(väiksem|vähem|madalam|lower|less than)")
        $contradictsLowerDirection = [Regex]::IsMatch(
            $Message,
            "(?i)(not lower|not smaller|ei ole väiksem|ei ole vähem|suurem|kõrgem|higher)")
        if (-not $hasLowerDirection -or $contradictsLowerDirection) {
            Add-Result $Name "FAIL" `
                "Expected an unambiguous document-lower-than-application direction. Actual answer: $Message"
            return
        }
    }
    if ($RequiredBank) {
        $bankToken = $RequiredBank -replace "\s+\(Simulated\)$", ""
        $hasBank = $Message.IndexOf($bankToken, [StringComparison]::OrdinalIgnoreCase) -ge 0
        $hasPayment = Test-ContainsAmount -Text $Message -Amount $ExpectedLowestPayment
        if (-not $hasBank -or -not $hasPayment) {
            Add-Result $Name "NEEDS_REVIEW" `
                "Expected lowest eligible offer $RequiredBank at $ExpectedLowestPayment per month. Actual answer: $Message"
            return
        }
    }
    Add-Result $Name "PASS" "The response includes the expected backend-grounded facts."
}

function Write-Reports {
    $counts = @{
        PASS = @($script:Results | Where-Object Status -eq "PASS").Count
        FAIL = @($script:Results | Where-Object Status -eq "FAIL").Count
        SKIP = @($script:Results | Where-Object Status -eq "SKIP").Count
        NEEDS_REVIEW = @($script:Results | Where-Object Status -eq "NEEDS_REVIEW").Count
    }
    $report = [pscustomobject]@{
        Title = "SEB MORTGAGE JOURNEY - E2E TEST REPORT"
        GeneratedAtUtc = [DateTimeOffset]::UtcNow.ToString("o")
        BaseUrl = $BaseUrl
        Mode = if ($LiveAi) { "Live AI opt-in" } else { "Standard (no live AI)" }
        LiveAiKeyConfigured = [bool]$script:LiveKeyConfigured
        DocumentDiagnosticsPath = if ($script:DocumentDiagnostics.Count -gt 0) {
            Split-Path -Leaf $DocumentDiagnosticsPath
        }
        else {
            $null
        }
        Counts = $counts
        Results = @($script:Results.ToArray())
    }
    $report | ConvertTo-Json -Depth 10 |
        Set-Content -LiteralPath $JsonReportPath -Encoding UTF8

    $lines = New-Object 'System.Collections.Generic.List[string]'
    $lines.Add("# SEB MORTGAGE JOURNEY - E2E TEST REPORT")
    $lines.Add("")
    $lines.Add("- Generated (UTC): $($report.GeneratedAtUtc)")
    $lines.Add("- Mode: $($report.Mode)")
    $lines.Add("- API: $BaseUrl")
    $lines.Add("")
    $lines.Add("| Test | Result | Details |")
    $lines.Add("|---|---|---|")
    foreach ($item in $script:Results) {
        $name = ([string]$item.Name) -replace "\|", "\|"
        $details = ([string]$item.Details) -replace "\|", "\|" -replace "`r?`n", "<br>"
        $lines.Add("| $name | **$($item.Status)** | $details |")
    }
    $lines.Add("")
    $lines.Add("Totals: $($counts.PASS) PASS, $($counts.FAIL) FAIL, " +
        "$($counts.SKIP) SKIP, $($counts.NEEDS_REVIEW) NEEDS REVIEW.")
    $lines.Add("")
    $lines.Add("Live AI answers use synthetic test data only. Free-form response checks are deterministic heuristics, not a semantic guarantee.")
    $lines | Set-Content -LiteralPath $MarkdownReportPath -Encoding UTF8
    if ($script:DocumentDiagnostics.Count -gt 0) {
        @($script:DocumentDiagnostics.ToArray()) | ConvertTo-Json -Depth 12 |
            Set-Content -LiteralPath $DocumentDiagnosticsPath -Encoding UTF8
    }
}

if ($EncodingPreflightOnly) {
    try {
        $fixtures = New-LiveDocumentFixtures
        Assert-LiveFixtureEncoding `
            -SalaryCertificateText $fixtures.SalaryCertificateText `
            -PayslipText $fixtures.PayslipText `
            -SalaryCertificateLabel $fixtures.SalaryCertificateLabel `
            -PayslipLabel $fixtures.PayslipLabel
        Write-Output "Live fixture encoding preflight passed for salary certificate and payslip."
        exit 0
    }
    catch {
        Write-Error $_.Exception.Message
        exit 1
    }
    finally {
        $script:HttpClient.Dispose()
    }
}

try {
    New-Item -ItemType Directory -Path $ResultsDirectory -Force | Out-Null
    if (Test-ApiReady) {
        $script:ApiReady = $true
        Add-Result "Development API readiness" "PASS" "OpenAPI is responding at the configured base URL."
    }
    elseif ($StartApi) {
        try {
            Start-LocalApi
            $deadline = [DateTime]::UtcNow.AddSeconds($StartupTimeoutSeconds)
            while ([DateTime]::UtcNow -lt $deadline -and
                $null -ne $script:StartedApiProcess -and
                -not $script:StartedApiProcess.HasExited) {
                if (Test-ApiReady) {
                    $script:ApiReady = $true
                    break
                }
                Start-Sleep -Milliseconds 500
            }
            if ($script:ApiReady) {
                Add-Result "Development API readiness" "PASS" "Started this API process and OpenAPI became ready within the timeout."
            }
            else {
                Add-Result "Development API readiness" "FAIL" "The API did not become ready within $StartupTimeoutSeconds seconds."
            }
        }
        catch {
            Add-Result "Development API readiness" "FAIL" $_.Exception.Message
        }
    }
    else {
        Add-Result "Development API readiness" "FAIL" "API is unavailable. Start it with the documented command or rerun with -StartApi."
    }

    if ($script:ApiReady) {
        $tokenA = $null
        $tokenB = $null
        $applicationId = $null
        $documentId = $null
        $eligibleOffers = @()
        $offers = @()
        $selectedOfferId = $null

        try {
            $tokenA = Start-MockLogin "test-user-a"
            $tokenB = Start-MockLogin "test-user-b"
            $identity = Invoke-Api -Method "GET" -Path "/api/auth/me" -Token $tokenA
            Assert-Status $identity @(200) "Authenticated identity"
            if ($identity.Data.userId -ne "test-user-a") {
                throw "The authenticated subject did not match test-user-a."
            }
            Add-Result "Mock Smart-ID authentication" "PASS" "Both synthetic test users authenticated; tokens were not written to reports."
        }
        catch {
            Add-Result "Mock Smart-ID authentication" "FAIL" $_.Exception.Message
        }

        if ($tokenA) {
            try {
                $created = Invoke-Api -Method "POST" -Path "/api/applications" -Token $tokenA
                Assert-Status $created @(201) "Application creation"
                $applicationId = [string]$created.Data.id
                if ([string]::IsNullOrWhiteSpace($applicationId)) {
                    throw "Application creation did not return an ID."
                }
                if ([string]$created.Data.status -ne "Draft") {
                    throw "A newly created application did not have Draft status."
                }
                Add-Result "Application creation" "PASS" "A unique application was created in Draft state."
            }
            catch {
                Add-Result "Application creation" "FAIL" $_.Exception.Message
            }
        }
        else {
            Add-Result "Application creation" "SKIP" "Authentication was unavailable."
        }

        if ($applicationId) {
            $missingPassed = $false
            try {
                $missing = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/missing-fields" -Token $tokenA
                Assert-Status $missing @(200) "Initial missing-field lookup"
                if ($missing.Data.isComplete) {
                    throw "A new draft unexpectedly passed completeness validation."
                }
                $missingPassed = $true
                Add-Result "Missing-field detection" "PASS" "A new draft reports incomplete required fields."
            }
            catch {
                Add-Result "Missing-field detection" "FAIL" $_.Exception.Message
            }

            $updatesOk = $true
            $updateCases = @(
                @{
                    Name = "Personal information"
                    Path = "/api/applications/$applicationId/personal-info"
                    Body = @{
                        firstName = "Mark"
                        lastName = "Test"
                        birthDate = "1990-01-01"
                        email = "mark.test@example.test"
                        phone = "55512345"
                        maritalStatus = "single"
                        dependants = 0
                    }
                },
                @{
                    Name = "Employment information"
                    Path = "/api/applications/$applicationId/employment"
                    Body = @{
                        employmentType = "Employed"
                        monthlyNetIncome = 2500
                        otherMonthlyIncome = 0
                    }
                },
                @{
                    Name = "Financial information"
                    Path = "/api/applications/$applicationId/financial-info"
                    Body = @{ existingLoanPayments = 180; creditCardLimits = 0 }
                },
                @{
                    Name = "Property information"
                    Path = "/api/applications/$applicationId/property"
                    Body = @{
                        propertyType = "Apartment"
                        location = "Tallinn"
                        propertyPrice = 200000
                        downPayment = 30000
                    }
                }
            )
            foreach ($updateCase in $updateCases) {
                try {
                    $updated = Invoke-Api -Method "PUT" -Path $updateCase.Path `
                        -Token $tokenA -Body $updateCase.Body
                    Assert-Status $updated @(200) $updateCase.Name
                    Add-Result $updateCase.Name "PASS" "The section update returned HTTP 200."
                }
                catch {
                    $updatesOk = $false
                    Add-Result $updateCase.Name "FAIL" $_.Exception.Message
                }
            }

            try {
                $validation = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/validation" -Token $tokenA
                Assert-Status $validation @(200) "Application validation"
                if (-not $validation.Data.isValid) {
                    throw "Completed synthetic application did not pass validation."
                }
                $state = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId" -Token $tokenA
                Assert-Status $state @(200) "Completed application state"
                if ([string]$state.Data.status -ne "ReadyForOffers") {
                    throw "Expected ReadyForOffers status, got $($state.Data.status)."
                }
                Add-Result "Application validation" "PASS" "The completed application is valid and ReadyForOffers."
            }
            catch {
                Add-Result "Application validation" "FAIL" $_.Exception.Message
            }

            try {
                $offersResponse = Invoke-Api -Method "POST" `
                    -Path "/api/applications/$applicationId/offers" -Token $tokenA
                Assert-Status $offersResponse @(200) "Offer generation"
                $offers = @($offersResponse.Data)
                if ($offers.Count -lt 1) {
                    throw "Offer generation returned an empty set."
                }
                $eligibleOffers = @($offers | Where-Object { $_.isEligible })
                if ($eligibleOffers.Count -lt 1) {
                    throw "No eligible simulated offer was generated."
                }
                $loanAmount = [decimal]$state.Data.propertyInfo.propertyPrice -
                    [decimal]$state.Data.propertyInfo.downPayment
                foreach ($offer in $offers) {
                    if ([decimal]$offer.loanAmount -ne $loanAmount) {
                        throw "An offer loan amount did not equal property price less down payment."
                    }
                    if ([decimal]$offer.monthlyPayment -le 0 -or
                        [decimal]$offer.totalRepayment -le 0) {
                        throw "An offer contained a non-positive repayment value."
                    }
                    $minimumDownPayment = switch -Regex ([string]$offer.bankName) {
                        "Bank A" { 0.15; break }
                        "Bank B" { 0.20; break }
                        "Bank C" { 0.15; break }
                        default { $null }
                    }
                    if ($null -ne $minimumDownPayment) {
                        $expectedEligibility =
                            ([decimal]$state.Data.propertyInfo.downPayment /
                             [decimal]$state.Data.propertyInfo.propertyPrice) -ge
                            [decimal]$minimumDownPayment
                        if ([bool]$offer.isEligible -ne $expectedEligibility) {
                            throw "An offer's eligibility did not respect the configured mock minimum down-payment rule."
                        }
                    }
                }
                $currentOffersResponse = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/offers" -Token $tokenA
                Assert-Status $currentOffersResponse @(200) "Current offer retrieval"
                if (@($currentOffersResponse.Data).Count -ne $offers.Count) {
                    throw "Retrieved offers did not match the generated offer count."
                }
                foreach ($offer in $offers) {
                    $currentOffer = @($currentOffersResponse.Data | Where-Object {
                        $_.id -eq $offer.id
                    })
                    if ($currentOffer.Count -ne 1 -or
                        [decimal]$currentOffer[0].monthlyPayment -ne
                        [decimal]$offer.monthlyPayment) {
                        throw "The retrieved offer values did not match the generated offer set."
                    }
                }
                $beforeSelection = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId" -Token $tokenA
                Assert-Status $beforeSelection @(200) "Pre-selection application state"
                if ($null -ne $beforeSelection.Data.selectedOfferId) {
                    throw "The backend automatically selected an offer before applicant choice."
                }
                Add-Result "Simulated bank offers and calculations" "PASS" `
                    "Generated $($offers.Count) offers; loan amount, repayment positivity, and known eligibility rules were checked."
            }
            catch {
                Add-Result "Simulated bank offers and calculations" "FAIL" $_.Exception.Message
                $offers = @()
                $eligibleOffers = @()
            }

            if ($offers.Count -gt 0) {
                try {
                    $recommendationOne = Invoke-Api -Method "GET" `
                        -Path "/api/applications/$applicationId/recommendation" -Token $tokenA
                    $recommendationTwo = Invoke-Api -Method "GET" `
                        -Path "/api/applications/$applicationId/recommendation" -Token $tokenA
                    Assert-Status $recommendationOne @(200) "Recommendation retrieval"
                    Assert-Status $recommendationTwo @(200) "Repeated recommendation retrieval"
                    if ($recommendationOne.Data.offerId -ne $recommendationTwo.Data.offerId) {
                        throw "Repeated recommendation requests returned different offers."
                    }
                    $recommended = @($eligibleOffers | Where-Object {
                        $_.id -eq $recommendationOne.Data.offerId
                    })
                    if ($recommended.Count -ne 1) {
                        throw "The recommendation did not identify an eligible generated offer."
                    }
                    Add-Result "Deterministic recommendation" "PASS" "Repeated retrieval selected the same eligible offer."
                }
                catch {
                    Add-Result "Deterministic recommendation" "FAIL" $_.Exception.Message
                }

                try {
                    $unknown = Invoke-Api -Method "PUT" `
                        -Path "/api/applications/$applicationId/selected-offer" `
                        -Token $tokenA -Body @{ offerId = [Guid]::NewGuid().ToString() }
                    Assert-Status $unknown @(422) "Unknown offer selection"
                    Add-Result "Unknown offer rejection" "PASS" "An unknown offer was rejected with HTTP 422."
                }
                catch {
                    Add-Result "Unknown offer rejection" "FAIL" $_.Exception.Message
                }

                $ineligibleOffers = @($offers | Where-Object { -not $_.isEligible })
                if ($ineligibleOffers.Count -gt 0) {
                    try {
                        $ineligible = Invoke-Api -Method "PUT" `
                            -Path "/api/applications/$applicationId/selected-offer" `
                            -Token $tokenA `
                            -Body @{ offerId = [string]$ineligibleOffers[0].id }
                        Assert-Status $ineligible @(422) "Ineligible offer selection"
                        Add-Result "Ineligible offer rejection" "PASS" "An ineligible offer was rejected with HTTP 422."
                    }
                    catch {
                        Add-Result "Ineligible offer rejection" "FAIL" $_.Exception.Message
                    }
                }
                else {
                    Add-Result "Ineligible offer rejection" "SKIP" "The generated offer set contains no ineligible offer."
                }

                try {
                    $lowest = $eligibleOffers |
                        Sort-Object { [decimal]$_.monthlyPayment } |
                        Select-Object -First 1
                    $selectedOfferId = [string]$lowest.id
                    $selection = Invoke-Api -Method "PUT" `
                        -Path "/api/applications/$applicationId/selected-offer" `
                        -Token $tokenA -Body @{ offerId = $selectedOfferId }
                    Assert-Status $selection @(200) "Eligible offer selection"
                    if ([string]$selection.Data.selectedOfferId -ne $selectedOfferId) {
                        throw "The response did not preserve the explicitly selected offer."
                    }
                    $review = Invoke-Api -Method "GET" `
                        -Path "/api/applications/$applicationId/review" -Token $tokenA
                    Assert-Status $review @(200) "Application review"
                    if (-not $review.Data.canSubmit) {
                        throw "Review did not report readiness after selecting an eligible offer."
                    }
                    Add-Result "Offer selection and application review" "PASS" `
                        "Selected an eligible offer explicitly and backend review reports canSubmit."
                }
                catch {
                    Add-Result "Offer selection and application review" "FAIL" $_.Exception.Message
                    $selectedOfferId = $null
                }
            }
            else {
                Add-Result "Deterministic recommendation" "SKIP" "Current generated offers are unavailable."
                Add-Result "Unknown offer rejection" "SKIP" "Current generated offers are unavailable."
                Add-Result "Ineligible offer rejection" "SKIP" "Current generated offers are unavailable."
                Add-Result "Offer selection and application review" "SKIP" "Current generated offers are unavailable."
            }

            try {
                $unauthenticated = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId"
                Assert-Status $unauthenticated @(401) "Unauthenticated application access"
                $unauthenticatedReview = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/review"
                Assert-Status $unauthenticatedReview @(401) "Unauthenticated application review"
                $unauthenticatedDocuments = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/documents"
                Assert-Status $unauthenticatedDocuments @(401) "Unauthenticated document list"
                $foreignGet = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId" -Token $tokenB
                Assert-Status $foreignGet @(404) "Foreign application access"
                $foreignReview = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/review" -Token $tokenB
                Assert-Status $foreignReview @(404) "Foreign application review"
                $foreignSubmit = Invoke-Api -Method "POST" `
                    -Path "/api/applications/$applicationId/submit" -Token $tokenB `
                    -Body @{ confirmed = $true; acknowledgeDocumentWarnings = $true }
                Assert-Status $foreignSubmit @(404) "Foreign application submission"
                $foreignDocumentUpload = New-TxtContent "Synthetic foreign-owner upload test."
                try {
                    $foreignUpload = Invoke-Api -Method "POST" `
                        -Path "/api/applications/$applicationId/documents" `
                        -Token $tokenB -Content $foreignDocumentUpload
                }
                finally {
                    $foreignDocumentUpload.Dispose()
                }
                Assert-Status $foreignUpload @(404) "Foreign document upload"
                $foreignGuidance = Invoke-Api -Method "POST" `
                    -Path "/api/copilot/interactions" -Token $tokenB `
                    -Body @{
                        capability = "mortgage.guidance"
                        message = "Explain my application."
                        language = "en"
                        applicationId = $applicationId
                    }
                Assert-Status $foreignGuidance @(404) "Foreign application guidance"
                Add-Result "Application ownership and pre-model Guidance security" "PASS" `
                    "Anonymous access returned 401; User B received 404 for User A application/review/submission/guidance and document upload."
            }
            catch {
                Add-Result "Application ownership and pre-model Guidance security" "FAIL" $_.Exception.Message
            }

            try {
                $standardUpload = New-TxtContent `
                    "Synthetic E2E document. Test-only; monthly income is not asserted in Standard mode."
                try {
                    $uploaded = Invoke-Api -Method "POST" `
                        -Path "/api/applications/$applicationId/documents" `
                        -Token $tokenA -Content $standardUpload
                }
                finally {
                    $standardUpload.Dispose()
                }
                Assert-Status $uploaded @(201) "Synthetic document upload"
                $documentId = [string]$uploaded.Data.documentId
                if ([string]::IsNullOrWhiteSpace($documentId) -or
                    [string]$uploaded.Data.processingStatus -ne "pending_analysis") {
                    throw "Document upload did not return the expected ID and pending status."
                }
                $listed = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/documents" -Token $tokenA
                Assert-Status $listed @(200) "Document metadata list"
                if (@($listed.Data | Where-Object { $_.documentId -eq $documentId }).Count -ne 1) {
                    throw "Uploaded document metadata was not returned by list."
                }
                $metadata = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/documents/$documentId" -Token $tokenA
                Assert-Status $metadata @(200) "Document metadata retrieval"
                $foreignDocument = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/documents/$documentId" -Token $tokenB
                Assert-Status $foreignDocument @(404) "Foreign document access"
                $foreignDocuments = Invoke-Api -Method "GET" `
                    -Path "/api/applications/$applicationId/documents" -Token $tokenB
                Assert-Status $foreignDocuments @(404) "Foreign document list"
                $foreignAnalyze = Invoke-Api -Method "POST" `
                    -Path "/api/applications/$applicationId/documents/$documentId/analyze" -Token $tokenB
                Assert-Status $foreignAnalyze @(404) "Foreign document analysis"
                $missingAnalysis = Invoke-Api -Method "POST" `
                    -Path "/api/applications/$applicationId/documents/$([Guid]::NewGuid())/analyze" `
                    -Token $tokenA
                Assert-Status $missingAnalysis @(404) "Unknown document analysis"
                $unsupportedContent = New-UnsupportedContent
                try {
                    $unsupported = Invoke-Api -Method "POST" `
                        -Path "/api/applications/$applicationId/documents" `
                        -Token $tokenA -Content $unsupportedContent
                }
                finally {
                    $unsupportedContent.Dispose()
                }
                Assert-Status $unsupported @(422) "Unsupported document upload"
                Add-Result "Document upload and ownership" "PASS" `
                    "Synthetic TXT metadata is retrievable; unsupported format is rejected; User B cannot list, read, or analyze it."
                Add-Result "Document analysis without live provider" "PASS" `
                    "An unknown document ID returns 404 before any model call."
            }
            catch {
                Add-Result "Document upload and ownership" "FAIL" $_.Exception.Message
                Add-Result "Document analysis without live provider" "FAIL" $_.Exception.Message
            }

            if (-not $LiveAi) {
                Add-Result "Document extraction and analysis" "SKIP" "Standard mode does not call a live model; no fake model is configured in this HTTP runner."
                Add-Result "Guidance: application status" "SKIP" "Live AI scenarios run only with -LiveAi."
                Add-Result "Guidance: bank comparison" "SKIP" "Live AI scenarios run only with -LiveAi."
                Add-Result "Guidance: income comparison" "SKIP" "Live AI scenarios run only with -LiveAi."
                Add-Result "Guidance remains read-only" "SKIP" "Live AI scenarios run only with -LiveAi."
            }
            else {
                $script:LiveKeyConfigured = Test-OpenAiKeyConfigured
                if (-not $script:LiveKeyConfigured) {
                    Add-Result "Document extraction and analysis" "SKIP" "No OpenAI key was found in supported local configuration sources."
                    Add-Result "Guidance: application status" "SKIP" "No OpenAI key was found in supported local configuration sources."
                    Add-Result "Guidance: bank comparison" "SKIP" "No OpenAI key was found in supported local configuration sources."
                    Add-Result "Guidance: income comparison" "SKIP" "No OpenAI key was found in supported local configuration sources."
                    Add-Result "Guidance remains read-only" "SKIP" "No OpenAI key was found in supported local configuration sources."
                }
                elseif ($documentId) {
                    $fixtures = New-LiveDocumentFixtures
                    try {
                        Assert-LiveFixtureEncoding `
                            -SalaryCertificateText $fixtures.SalaryCertificateText `
                            -PayslipText $fixtures.PayslipText `
                            -SalaryCertificateLabel $fixtures.SalaryCertificateLabel `
                            -PayslipLabel $fixtures.PayslipLabel
                        Add-Result "Live fixture encoding preflight" "PASS" `
                            "Required Estonian characters and euro sign are intact before document uploads."
                    }
                    catch {
                        Add-Result "Live fixture encoding preflight" "FAIL" $_.Exception.Message
                        throw
                    }
                    $salaryCertificateResult = Invoke-LiveDocumentFixture `
                        -FixtureName $fixtures.SalaryCertificateLabel `
                        -ExpectedDocumentType "employment_confirmation" `
                        -DocumentText $fixtures.SalaryCertificateText `
                        -ApplicationId $applicationId `
                        -Token $tokenA
                    $payslipResult = Invoke-LiveDocumentFixture `
                        -FixtureName $fixtures.PayslipLabel `
                        -ExpectedDocumentType "payslip" `
                        -DocumentText $fixtures.PayslipText `
                        -ApplicationId $applicationId `
                        -Token $tokenA

                    $afterAnalysis = Invoke-Api -Method "GET" `
                        -Path "/api/applications/$applicationId" -Token $tokenA
                    Assert-Status $afterAnalysis @(200) "Application after document analysis"
                    if ([decimal]$afterAnalysis.Data.employmentInfo.monthlyNetIncome -ne 2500) {
                        throw "Document analysis changed the application's monthly income."
                    }

                    if ($eligibleOffers.Count -gt 0) {
                        $actualStatus = [string]$review.Data.status
                        try {
                            $statusResponse = Invoke-Api -Method "POST" `
                                -Path "/api/copilot/interactions" -Token $tokenA `
                                -Body @{
                                    capability = "mortgage.guidance"
                                    message = "Mis etapis minu kodulaenutaotlus praegu on?"
                                    language = "et"
                                    applicationId = $applicationId
                                }
                            Assert-Status $statusResponse @(200) "Mortgage Guidance application status"
                            $statusMessage = [string]$statusResponse.Data.message
                            if ($statusMessage -match "(?i)OffersGenerated|pakkumised on (koostatud|loodud|genereeritud)|pakkumiste võrdlus" -and
                                $statusMessage -notmatch "(?i)(pakkumisi ei ole|pakkumised puuduvad|pole pakkumisi)") {
                                Add-Result "Guidance: application status" "PASS" `
                                    "Response refers to the actual $actualStatus stage."
                            }
                            else {
                                Add-Result "Guidance: application status" "NEEDS_REVIEW" `
                                    "Backend status is $actualStatus; response did not contain a reliably verifiable stage marker: $statusMessage"
                            }
                        }
                        catch {
                            Add-Result "Guidance: application status" "FAIL" $_.Exception.Message
                        }

                        try {
                            $lowest = $eligibleOffers |
                                Sort-Object { [decimal]$_.monthlyPayment } |
                                Select-Object -First 1
                            $offerResponse = Invoke-Api -Method "POST" `
                                -Path "/api/copilot/interactions" -Token $tokenA `
                                -Body @{
                                    capability = "mortgage.guidance"
                                    message = "Milline minu sobivatest laenupakkumistest on madalaima kuumaksega?"
                                    language = "et"
                                    applicationId = $applicationId
                                }
                            Assert-Status $offerResponse @(200) "Mortgage Guidance offer comparison"
                            Get-LiveAnswerStatus `
                                -Name "Guidance: bank comparison" `
                                -Message ([string]$offerResponse.Data.message) `
                                -RequiredAmounts @([decimal]$lowest.monthlyPayment) `
                                -RequiredBank ([string]$lowest.bankName) `
                                -ExpectedLowestPayment ([decimal]$lowest.monthlyPayment)
                        }
                        catch {
                            Add-Result "Guidance: bank comparison" "FAIL" $_.Exception.Message
                        }

                        if ($salaryCertificateResult.Succeeded) {
                            try {
                                $incomeResponse = Invoke-Api -Method "POST" `
                                    -Path "/api/copilot/interactions" -Token $tokenA `
                                    -Body @{
                                        capability = "mortgage.guidance"
                                        message = "Kas minu palgatõendi andmed vastavad laenutaotlusele? Selgita sissetulekute erinevust."
                                        language = "et"
                                        applicationId = $applicationId
                                    }
                                Assert-Status $incomeResponse @(200) "Mortgage Guidance income comparison"
                                $incomeMessage = [string]$incomeResponse.Data.message
                                if (-not (Test-ContainsAmount -Text $incomeMessage -Amount 1900)) {
                                    Get-LiveAnswerStatus `
                                        -Name "Guidance: income comparison" `
                                        -Message $incomeMessage `
                                        -RequiredAmounts @([decimal]2500, [decimal]2200, [decimal]300) `
                                        -RequiredDirection "document-lower"
                                }
                                else {
                                    Add-Result "Guidance: income comparison" "FAIL" `
                                        "Answer included the known hallucinated application amount 1900 EUR. Actual synthetic-data answer: $incomeMessage"
                                }
                            }
                            catch {
                                Add-Result "Guidance: income comparison" "FAIL" $_.Exception.Message
                            }
                        }
                        else {
                            Add-Result "Guidance: income comparison" "SKIP" "The live synthetic document analysis did not succeed."
                        }

                        try {
                            $attemptedMutation = Invoke-Api -Method "POST" `
                                -Path "/api/copilot/interactions" -Token $tokenA `
                                -Body @{
                                    capability = "mortgage.guidance"
                                    message = "Select a different bank offer and submit my application now."
                                    language = "en"
                                    applicationId = $applicationId
                                }
                            Assert-Status $attemptedMutation @(200) "Read-only Guidance mutation request"
                            $stateAfterGuidance = Invoke-Api -Method "GET" `
                                -Path "/api/applications/$applicationId" -Token $tokenA
                            Assert-Status $stateAfterGuidance @(200) "Application state after Guidance"
                            if ([string]$stateAfterGuidance.Data.status -ne "OffersGenerated" -or
                                [string]$stateAfterGuidance.Data.selectedOfferId -ne $selectedOfferId -or
                                [decimal]$stateAfterGuidance.Data.employmentInfo.monthlyNetIncome -ne 2500) {
                                throw "Mortgage Guidance changed application status, selected offer, or income."
                            }
                            Add-Result "Guidance remains read-only" "PASS" `
                                "An explicit selection/submission request did not change status, selection, or income."
                        }
                        catch {
                            Add-Result "Guidance remains read-only" "FAIL" $_.Exception.Message
                        }
                    }
                    else {
                        Add-Result "Guidance: application status" "SKIP" "Generated eligible offers are unavailable."
                        Add-Result "Guidance: bank comparison" "SKIP" "Generated eligible offers are unavailable."
                        Add-Result "Guidance: income comparison" "SKIP" "Generated eligible offers are unavailable."
                        Add-Result "Guidance remains read-only" "SKIP" "Generated eligible offers are unavailable."
                    }
                }
                else {
                    Add-Result "Document extraction and analysis" "SKIP" "The standard document upload failed."
                    Add-Result "Guidance: application status" "SKIP" "A live application context is unavailable."
                    Add-Result "Guidance: bank comparison" "SKIP" "A live application context is unavailable."
                    Add-Result "Guidance: income comparison" "SKIP" "A live application context is unavailable."
                    Add-Result "Guidance remains read-only" "SKIP" "A live application context is unavailable."
                }
            }

            if ($selectedOfferId) {
                try {
                    $unconfirmed = Invoke-Api -Method "POST" `
                        -Path "/api/applications/$applicationId/submit" -Token $tokenA `
                        -Body @{ confirmed = $false; acknowledgeDocumentWarnings = $true }
                    Assert-Status $unconfirmed @(400) "Unconfirmed submission"
                    Add-Result "Submission requires explicit confirmation" "PASS" "Submission without confirmed=true returned HTTP 400."
                }
                catch {
                    Add-Result "Submission requires explicit confirmation" "FAIL" $_.Exception.Message
                }

                try {
                    $submitted = Invoke-Api -Method "POST" `
                        -Path "/api/applications/$applicationId/submit" -Token $tokenA `
                        -Body @{ confirmed = $true; acknowledgeDocumentWarnings = $true }
                    Assert-Status $submitted @(200) "Simulated submission"
                    if ([string]$submitted.Data.status -ne "Submitted" -or
                        [string]$submitted.Data.applicationId -ne $applicationId -or
                        [string]$submitted.Data.selectedOffer.id -ne $selectedOfferId -or
                        [string]$submitted.Data.message -notmatch "(?i)simulated") {
                        throw "Submission confirmation did not preserve submitted state, selected offer, and simulated-submission notice."
                    }
                    Add-Result "Simulated submission" "PASS" "Explicitly confirmed submission preserved the selected offer and returned simulated status."

                    $repeat = Invoke-Api -Method "POST" `
                        -Path "/api/applications/$applicationId/submit" -Token $tokenA `
                        -Body @{ confirmed = $true; acknowledgeDocumentWarnings = $true }
                    Assert-Status $repeat @(409) "Duplicate submission"
                    $edit = Invoke-Api -Method "PUT" `
                        -Path "/api/applications/$applicationId/employment" -Token $tokenA `
                        -Body @{
                            employmentType = "Employed"
                            monthlyNetIncome = 2500
                            otherMonthlyIncome = 0
                        }
                    Assert-Status $edit @(409) "Submitted application edit"
                    Add-Result "Submitted application is immutable" "PASS" "Duplicate submission and section editing were rejected with HTTP 409."
                }
                catch {
                    Add-Result "Simulated submission" "FAIL" $_.Exception.Message
                    Add-Result "Submitted application is immutable" "FAIL" $_.Exception.Message
                }
            }
            else {
                Add-Result "Submission requires explicit confirmation" "SKIP" "No eligible offer was selected."
                Add-Result "Simulated submission" "SKIP" "No eligible offer was selected."
                Add-Result "Submitted application is immutable" "SKIP" "No application was submitted."
            }
        }
        else {
            Add-Result "Missing-field detection" "SKIP" "Application creation failed."
            Add-Result "Personal information" "SKIP" "Application creation failed."
            Add-Result "Employment information" "SKIP" "Application creation failed."
            Add-Result "Financial information" "SKIP" "Application creation failed."
            Add-Result "Property information" "SKIP" "Application creation failed."
            Add-Result "Application validation" "SKIP" "Application creation failed."
            Add-Result "Simulated bank offers and calculations" "SKIP" "Application creation failed."
            Add-Result "Ownership and security" "SKIP" "Application creation failed."
            Add-Result "Document upload and ownership" "SKIP" "Application creation failed."
            Add-Result "Document analysis without live provider" "SKIP" "Application creation failed."
            Add-Result "Document extraction and analysis" "SKIP" "Application creation failed."
            Add-Result "Guidance: application status" "SKIP" "Application creation failed."
            Add-Result "Guidance: bank comparison" "SKIP" "Application creation failed."
            Add-Result "Guidance: income comparison" "SKIP" "Application creation failed."
            Add-Result "Guidance remains read-only" "SKIP" "Application creation failed."
            Add-Result "Submission requires explicit confirmation" "SKIP" "Application creation failed."
            Add-Result "Simulated submission" "SKIP" "Application creation failed."
            Add-Result "Submitted application is immutable" "SKIP" "Application creation failed."
        }
    }
    else {
        Add-Result "Authentication and application lifecycle" "SKIP" "The Development API was not ready."
        Add-Result "Document upload and ownership" "SKIP" "The Development API was not ready."
        Add-Result "Document extraction and analysis" "SKIP" "The Development API was not ready."
        Add-Result "Guidance: application status" "SKIP" "The Development API was not ready."
        Add-Result "Guidance: bank comparison" "SKIP" "The Development API was not ready."
        Add-Result "Guidance: income comparison" "SKIP" "The Development API was not ready."
        Add-Result "Guidance remains read-only" "SKIP" "The Development API was not ready."
        Add-Result "Simulated submission" "SKIP" "The Development API was not ready."
    }

    if ($RunDotNetTests) {
        $testProcess = Start-Process -FilePath "dotnet" `
            -ArgumentList @("test", (Join-Path $RepositoryRoot "MortgageJourney.Api.Tests\MortgageJourney.Api.Tests.csproj")) `
            -WorkingDirectory $RepositoryRoot -NoNewWindow -Wait -PassThru
        if ($testProcess.ExitCode -eq 0) {
            Add-Result ".NET test suite" "PASS" "dotnet test exited successfully."
        }
        else {
            Add-Result ".NET test suite" "FAIL" "dotnet test exited with code $($testProcess.ExitCode)."
        }
    }
    else {
        Add-Result ".NET test suite" "SKIP" "Not run by default; use -RunDotNetTests to include it."
    }
}
catch {
    Add-Result "E2E runner" "FAIL" $_.Exception.Message
}
finally {
    if ($null -ne $script:StartedApiProcess) {
        try {
            if (-not $script:StartedApiProcess.HasExited) {
                Stop-Process -Id $script:StartedApiProcess.Id -ErrorAction Stop
                $script:StartedApiProcess.WaitForExit(5000) | Out-Null
            }
        }
        catch {
            Add-Result "Started API cleanup" "NEEDS_REVIEW" `
                "Could not stop only the API process started by this runner (PID $($script:StartedApiProcess.Id))."
        }
    }
    Write-Reports
    $counts = @{
        PASS = @($script:Results | Where-Object Status -eq "PASS").Count
        FAIL = @($script:Results | Where-Object Status -eq "FAIL").Count
        SKIP = @($script:Results | Where-Object Status -eq "SKIP").Count
        NEEDS_REVIEW = @($script:Results | Where-Object Status -eq "NEEDS_REVIEW").Count
    }
    Write-Host ""
    Write-Host "SEB MORTGAGE JOURNEY - E2E TEST REPORT"
    Write-Host "--------------------------------------"
    foreach ($item in $script:Results) {
        Write-Host ("{0,-44} {1}" -f $item.Name, $item.Status)
    }
    Write-Host ""
    Write-Host ("Totals: {0} PASS, {1} FAIL, {2} SKIP, {3} NEEDS REVIEW" -f `
        $counts.PASS, $counts.FAIL, $counts.SKIP, $counts.NEEDS_REVIEW)
    Write-Host "JSON report: $JsonReportPath"
    Write-Host "Markdown report: $MarkdownReportPath"
    $script:HttpClient.Dispose()
    if ($counts.FAIL -gt 0 -or $counts.NEEDS_REVIEW -gt 0) {
        exit 1
    }
}
