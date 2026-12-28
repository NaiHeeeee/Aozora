// SPDX-License-Identifier: MPL-2.0
export const languages = { 'zh-CN': '简体中文', 'zh-TW': '繁體中文', en: 'English', ja: '日本語' }
export const routes = ['home', 'preview', 'download', 'changelog', 'guide', 'faq', 'license', 'privacy']
export const topics = ['options', 'music', 'camera', 'wallpaper']

export function route(lang, page) {
  return lang + '/' + (page === 'home' ? '' : page + '/')
}
