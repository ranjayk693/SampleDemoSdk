---
name: extract-patient-profile
description: Format a patient's health record into a standard patient profile (identity, vitals, diagnoses, allergies, visits). Use after reading a health record PDF.
---

# Extract patient profile

Produce the profile in this exact Markdown layout:

```
## Patient profile
| Field | Value |
|---|---|
| Patient ID | ... |
| Name | ... |
| Date of birth / Age | ... |
| Sex | ... |
| Blood group | ... |
| Primary physician | ... |

### Active diagnoses
- <diagnosis> (since <date>)

### Allergies
- <allergen> — <reaction>

### Vitals (latest)
| Vital | Value | Date |

### Visit history
| Date | Reason | Outcome |

### Images in record
- <image name> — <what it shows>
```

Rules:
- Copy identifiers exactly as written in the document.
- Use `Not documented` for missing fields; never guess.
- Mask all but the last 4 digits of any insurance or national ID number.
