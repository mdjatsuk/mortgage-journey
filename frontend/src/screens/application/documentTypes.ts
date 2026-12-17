type ExtractedField = { value: string | null; sourceEvidence: string | null; isReliable: boolean }
export type DocumentAnalysis = {
  documentId: string; documentType: string; analysisStatus: string
  extractedFields: {
    employeeName: ExtractedField; employerName: ExtractedField; documentPeriod: ExtractedField
    netIncome: { amount: number | null; currency: string | null; period: string | null; sourceEvidence: string | null; isReliable: boolean }
  }
  comparisonResults: { fieldPath: string; status: string; applicationValue: string | null; documentValue: string | null; explanation: string }[]
  suggestedChanges: { fieldPath: string; currentValue: string; suggestedValue: string; reason: string }[]
  warnings: string[]
}
