/**
 * A reading from an outside source (such as a smart scale) for the entry form to fill in.
 * Every integration hands its reading over in this shape, so the form needn't know where it
 * came from. Missing or null values are left untouched.
 */
export interface ExternalReading {
  weightKg: number;
  fatPercent?: number | null;
  boneKg?: number | null;
}
