// The name the shell shows: the window title, the tray tooltip and the Explorer menu
// entry. It follows the app's language setting, never a fixed string.
'use strict';

const NAMES = { ar: 'نقل', en: 'Transfer' };
const langOf = s => (s && s.lang === 'en' ? 'en' : 'ar');
const appName = s => NAMES[langOf(s)];

module.exports = { appName, langOf, NAMES };
