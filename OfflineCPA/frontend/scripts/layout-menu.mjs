// In a short, narrow window the open menu has to sit over the page, never inside it.
import './harness-guard.mjs';
import { chromium } from 'playwright';

const browser = await chromium.launch({ executablePath: process.env.LAYOUT_BROWSER || undefined });
const page = await browser.newPage({ viewport: { width: 390, height: 400 } });
await page.goto('http://localhost:5173/');
await page.locator('.menu-btn').click();
const position = await page.locator('.menu').evaluate((menu) => getComputedStyle(menu).position);
await browser.close();
if (position !== 'fixed') {
  console.log(`menu 390x400: position ${position}, expected fixed`);
  process.exit(1);
}
console.log('menu 390x400: sits over the page');
