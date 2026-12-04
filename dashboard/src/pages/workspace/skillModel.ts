/** Skill ids are folder names: letters, digits, and dashes, starting with a letter or digit (SkillWriteRequest). */
export const SKILL_ID = /^[A-Za-z0-9][A-Za-z0-9-]*$/;

/** A new skill's starting SKILL.md: frontmatter, then the procedure. */
export function skillTemplate(id: string): string {
  return (
    '---\nname: ' +
    (id || 'my-skill') +
    '\ndescription: What this skill does and when to use it.\ncommands: []\n---\n\nDescribe the procedure here.\n'
  );
}

/** Categories are stored in kebab case (the server normalizes the same way). Blank clears the override. */
export function normalizeCategory(text: string): string {
  return text
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '');
}

/** Catalog key of a create-form problem, or null when the form can be saved. */
export function validateSkill(id: string, body: string): { field: 'id' | 'body'; key: string } | null {
  if (!id.trim()) return { field: 'id', key: 'errors.detail.Required' };
  if (!SKILL_ID.test(id.trim())) return { field: 'id', key: 'skills.idInvalid' };
  if (!body.trim()) return { field: 'body', key: 'errors.detail.Required' };
  return null;
}
