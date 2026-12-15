# 0050. Lists and documents are printed and exported from the list's own query, as Excel and PDF

Status: Accepted (2026-12-13).

## Decision

**The new pages (the four Procurement masters, the RFQ list and an open RFQ) can be printed and downloaded as Excel and as PDF.** Each list has `GET .../export?format=xlsx|pdf` (a download; the page's `export` right) and `GET .../print` (the same rows as a PDF the browser shows, to be printed from there; the page's `print` right); an RFQ has the same two under `.../rfqs/{id}/`. The rights are the ones the pages already had (`export`, `print`); the screens hide what a person may not do and the API still refuses it.

**What comes out is the list, not a second reading of the data.** The export asks the list's own handler for page after page of 200 (`ExportListHandler` over one `IListExportSource` per list), so the filter, the search, the sort and the person's reach over branches are exactly the screen's, and nothing is permitted or hidden differently. A list with more rows than the limit (`Exports:MaxRows`, 10,000 unless configuration says otherwise; it was 5,000 until the Manufacturer list passed that with an approved vendor list, and 5,700 manufacturers print in two seconds) is refused with `export.too_many_rows` and the number; it is never cut short, because a printout that quietly leaves rows out is worse than none. Every cell is the text the screen shows (dates and statuses in words, names and not ids); a supplier is shown by its ID only, as everywhere in an RFQ.

**One model, two writers.** A `TableDocument` (the company's letterhead, a title, facts, notes, the columns, the rows, who prepared it and when) is written by `TableDocumentWriter` as a workbook (numbers as numbers, text always written as text so nothing typed can be taken for a formula, headings kept in view, landscape and one page wide when printed) and as a landscape A4 PDF (headings on every page, the page count in the footer; a word longer than its column is cut into pieces on lines of its own, because a table cell does not break a word). The enquiry sheet of ADR 0049 uses the same helpers (`ExcelSheet`, `PdfText`, `PdfFonts`). The writers and their packages are those of ADR 0049; PDFsharp-MigraDoc stays at 6.2.4.

**Print is a PDF opened in a new tab.** The application fetches it with its own session (a header cannot be added to a navigation) and opens it as a blob. The API says `Content-Security-Policy: frame-ancestors 'none'` on a document that is to be shown, because the policy every API answer gets (`default-src 'none'`) would shut out the browser's PDF viewer; downloads keep the default. Whether the production page's own policy lets the browser show a blob PDF is checked against the production build (docs/deployment.md).

## Consequences

A list that has outgrown the limit has to be narrowed before it is printed; the limit is configuration. Dates are in the form `12 Dec 2026` and numbers in the invariant form, not in the person's locale. The lists of Administration, HR and Finance are not part of this; adding one is a source of about twenty lines and two actions on its controller.
