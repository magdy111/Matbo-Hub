// The words the native side shows on its own: dialog titles and the window title.
// The window's language lives in the UI's localStorage, which main.js cannot read, so
// the UI writes it to settings and these follow it.
'use strict';

const T = {
  ar: { project: 'اختيار ملف المشروع', save: 'حفظ الأرشيف', zip: 'اختيار الأرشيف', dir: 'اختيار المجلد', window: 'أرشيف المشاريع' },
  en: { project: 'Choose the project file', save: 'Save the archive', zip: 'Choose the archive', dir: 'Choose the folder', window: 'Project Archiver' }
};

const langOf = s => (s && s.lang === 'en' ? 'en' : 'ar');
const titles = s => T[langOf(s)];

module.exports = { titles, langOf, T };
