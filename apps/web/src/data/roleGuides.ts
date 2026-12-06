export interface TourStep {
  titleEn: string;
  titleBn: string;
  bodyEn: string;
  bodyBn: string;
  targetTestId?: string;
}

export interface RolePortalMeta {
  roleCode: string;
  slug: string;
  labelEn: string;
  labelBn: string;
  taglineEn: string;
  taglineBn: string;
  accentClass: string;
  guideStepsEn: string[];
  guideStepsBn: string[];
  tourSteps: TourStep[];
}

export const ROLE_PORTALS: RolePortalMeta[] = [
  {
    roleCode: 'GUARDIAN',
    slug: 'guardian',
    labelEn: 'Parent / Guardian',
    labelBn: 'অভিভাবক / পিতামাতা',
    taglineEn: 'Class & exam routines, results, growth chart, attendance & online fee payment.',
    taglineBn: 'সন্তানের রুটিন, ফলাফল, গ্রোথ চার্ট, উপস্থিতি ও অনলাইন ফি পরিশোধ।',
    accentClass: 'border-emerald-300 dark:border-emerald-800 bg-emerald-50/70 dark:bg-emerald-950/30',
    guideStepsEn: [
      'Choose Parent / Guardian on the Role Page, then Sign In (or Sign Up a new demo profile) using the demo password or your own password.',
      'Enter the 6-digit 2FA code from your Authenticator app — or type 000000 in Demo Mode.',
      'On your Parent Dashboard, switch between children, inspect Class Routine, Exam Routine, Attendance %, and Published Results with Growth Chart.',
      'Click Pay Fee Now on any due tuition/exam fee to pay instantly and generate a receipt (visible immediately in the Accounts role!).',
      'Click Sign Out when finished to return to the Role Page and try another role.'
    ],
    guideStepsBn: [
      'রোল পেজ থেকে অভিভাবক / পিতামাতা বেছে নিন এবং ডেমো বা নিজের পাসওয়ার্ড দিয়ে সাইন ইন (অথবা নতুন ডেমো সাইন আপ) করুন।',
      'অথেনটিকেটর অ্যাপ থেকে ৬ সংখ্যার 2FA কোড দিন — অথবা ডেমো মোডে 000000 ব্যবহার করুন।',
      'ড্যাশবোর্ডে সন্তানের ক্লাস রুটিন, পরীক্ষার রুটিন, উপস্থিতি (%) এবং প্রকাশিত ফলাফল ও গ্রোথ চার্ট দেখুন।',
      'বকেয়া টিউশন বা পরীক্ষার ফিতে Pay Fee Now ক্লিক করে তাৎক্ষণিক ফি পরিশোধ করুন (হিসাবরক্ষক রোলে সাথে সাথেই জমা দেখতে পাবেন)।',
      'অন্য রোল দেখতে অবশ্যই Sign Out করে মূল রোল পেজে ফিরে যান।'
    ],
    tourSteps: [
      {
        titleEn: 'Welcome to the Parent Portal',
        titleBn: 'অভিভাবক পোর্টালে স্বাগতম',
        bodyEn: 'Here you can track your child’s daily attendance, class & exam routines, published results, and academic growth.',
        bodyBn: 'এখান থেকে সন্তানের উপস্থিতি, ক্লাস ও পরীক্ষার রুটিন, প্রকাশিত ফলাফল এবং অগ্রগতি দেখতে পারবেন।',
      },
      {
        titleEn: 'Pay Fees & Sync Live with Accounts',
        titleBn: 'ফি পরিশোধ ও লাইভ হিসাব সমন্বয়',
        bodyEn: 'Any fee you pay here immediately updates the school’s Accounts ledger inside your private demo workspace.',
        bodyBn: 'এখানে পরিশোধ করা ফি আপনার ডেমো ওয়ার্কস্পেসের হিসাবরক্ষক লেজারে তাৎক্ষণিক যুক্ত হয়।',
      },
      {
        titleEn: 'Need Help Anytime? Use the 2-Minute Guide',
        titleBn: 'যেকোনো সময় সাহায্যের জন্য ২ মিনিটের গাইড দেখুন',
        bodyEn: 'Click the 2-Minute Guide button in the top bar anytime for simple step-by-step instructions for every role.',
        bodyBn: 'প্রতিটি রোলের সহজ নির্দেশনা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'STUDENT',
    slug: 'student',
    labelEn: 'Student',
    labelBn: 'শিক্ষার্থী',
    taglineEn: 'My class timetable, exam schedule, marks, GPA growth & school notices.',
    taglineBn: 'নিজের ক্লাস রুটিন, পরীক্ষার সূচি, নম্বর, জিপিএ গ্রোথ ও স্কুল নোটিশ।',
    accentClass: 'border-sky-300 dark:border-sky-800 bg-sky-50/70 dark:bg-sky-950/30',
    guideStepsEn: [
      'Select Student on the Role Page and Sign In or create a new demo student account.',
      'Complete 2FA with your Authenticator code (or 000000 in Demo Mode).',
      'View your Class Routine, Upcoming Exam Schedule, Attendance rate, and Term-by-Term GPA Growth.',
      'Open Notices & Zero-Leak Assistant to read student announcements or ask safe campus questions.',
      'Sign Out to return to the Role Selector.'
    ],
    guideStepsBn: [
      'রোল পেজ থেকে শিক্ষার্থী বেছে সাইন ইন অথবা নতুন ডেমো সাইন আপ করুন।',
      'অথেনটিকেটর কোড (অথবা ডেমো মোডে 000000) দিয়ে 2FA সম্পন্ন করুন।',
      'আপনার ক্লাস রুটিন, পরীক্ষার সূচি, উপস্থিতির হার এবং টার্ম-ভিত্তিক জিপিএ গ্রোথ দেখুন।',
      'শিক্ষার্থী নোটিশ পড়তে এবং নিরাপদ প্রশ্ন করতে Notices & Assistant ব্যবহার করুন।',
      'অন্য রোলে যেতে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Your Personal Student Hub',
        titleBn: 'আপনার শিক্ষার্থী ড্যাশবোর্ড',
        bodyEn: 'Check today’s class routine, upcoming exams, attendance percentage, and term results in one place.',
        bodyBn: 'ক্লাস রুটিন, আসন্ন পরীক্ষা, উপস্থিতি এবং পরীক্ষার ফলাফল এক জায়গাতেই দেখুন।',
      },
      {
        titleEn: 'Open the 2-Minute Guide Anytime',
        titleBn: 'যেকোনো সময় ২ মিনিটের গাইড খুলুন',
        bodyEn: 'Finish this tour and use the 2-Minute Guide button in the header whenever you need quick instructions.',
        bodyBn: 'প্রয়োজন হলে উপরের ২ মিনিটের গাইড বাটন থেকে সহজ ধাপগুলো দেখে নিতে পারেন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'TEACHER',
    slug: 'teacher',
    labelEn: 'Teacher',
    labelBn: 'শিক্ষক',
    taglineEn: 'Daily attendance marking, exam mark entry, timetable & assigned sections.',
    taglineBn: 'দৈনিক উপস্থিতি গ্রহণ, পরীক্ষার নম্বর এন্ট্রি, রুটিন ও নির্ধারিত শাখা।',
    accentClass: 'border-indigo-300 dark:border-indigo-800 bg-indigo-50/70 dark:bg-indigo-950/30',
    guideStepsEn: [
      'Select Teacher on the Role Page, Sign In with demo credentials (or Sign Up), and verify 2FA (000000 in Demo Mode).',
      'Review your teaching timetable, assigned sections, and today’s attendance count on your Teacher Workspace.',
      'Open Attendance from the sidebar to mark Present/Late/Absent or submit correction requests.',
      'Open Exams & Results to enter student marks, and Timetable to inspect period schedules.',
      'Sign Out when done to switch safely to another role.'
    ],
    guideStepsBn: [
      'রোল পেজ থেকে শিক্ষক বেছে সাইন ইন বা সাইন আপ করুন এবং 000000 দিয়ে 2FA যাচাই করুন।',
      'শিক্ষক ওয়ার্কস্পেসে আপনার ক্লাস রুটিন, নির্ধারিত শাখা ও আজকের উপস্থিতি দেখুন।',
      'সাইডবার থেকে Attendance-এ গিয়ে উপস্থিতি নিন এবং Exams-এ গিয়ে নম্বর এন্ট্রি করুন।',
      'ক্লাস সূচি দেখতে Timetable এবং নোটিশ দেখতে Notices ব্যবহার করুন।',
      'কাজ শেষে Sign Out করে রোল পেজে ফিরে যান।'
    ],
    tourSteps: [
      {
        titleEn: 'Teacher Workspace Overview',
        titleBn: 'শিক্ষক ওয়ার্কস্পেস পরিচিতি',
        bodyEn: 'View your teaching schedule, assigned classes, and quick links to Attendance and Exam Mark Entry.',
        bodyBn: 'আপনার ক্লাস রুটিন, নির্ধারিত শাখা এবং উপস্থিতি ও নম্বর এন্ট্রির শর্টকাট এখানে পাবেন।',
      },
      {
        titleEn: '2-Minute Guide in Header',
        titleBn: 'হেডারে ২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button anytime for a quick checklist of all Teacher and Admin features.',
        bodyBn: 'সব কাজের সহজ নির্দেশিকা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'ACCOUNTANT',
    slug: 'accountant',
    labelEn: 'Accounts',
    labelBn: 'হিসাব ও অর্থ',
    taglineEn: 'Fee collection, live parent payments, expense vouchers, cash close & Trial Balance.',
    taglineBn: 'ফি আদায়, অভিভাবকদের পেমেন্ট যাচাই, ব্যয় ভাউচার ও ট্রায়াল ব্যালেন্স।',
    accentClass: 'border-amber-300 dark:border-amber-800 bg-amber-50/70 dark:bg-amber-950/30',
    guideStepsEn: [
      'Select Accounts and Sign In (or Sign Up), then verify 2FA (000000 in Demo Mode).',
      'Check Dashboard KPIs — any fee paid by the Parent role in your workspace appears immediately in Fee Collected and Net Surplus.',
      'Open Fees & Billing to collect counter fees, view payment history, or print QR receipts.',
      'Open Accounting to post double-entry expense vouchers, close the daily cash box, and audit the balanced Trial Balance.',
      'Open Reports & Charts to export formula-safe CSV or PDF ledgers, then Sign Out.'
    ],
    guideStepsBn: [
      'হিসাব ও অর্থ রোলে সাইন ইন করুন এবং 000000 দিয়ে 2FA সম্পন্ন করুন।',
      'ড্যাশবোর্ডেই অভিভাবক রোলে পরিশোধ করা ফি এবং নিট উদ্বৃত্তের লাইভ হিসাব দেখুন।',
      'Fees & Billing থেকে কাউন্টার ফি আদায় এবং কিউআর রশিদ প্রিন্ট করুন।',
      'Accounting থেকে ব্যয় ভাউচার, ক্যাশ ক্লোজ এবং ট্রায়াল ব্যালেন্স যাচাই করুন।',
      'Reports থেকে CSV/PDF এক্সপোর্ট করুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Double-Entry School Accounting',
        titleBn: 'ডাবল-এন্ট্রি স্কুল অ্যাকাউন্টিং',
        bodyEn: 'Every fee payment automatically posts balanced Debit/Credit lines. Check Fees, Accounting, and Reports from the sidebar.',
        bodyBn: 'প্রতিটি ফি আদায় স্বয়ংক্রিয়ভাবে ডেবিট/ক্রেডিট লেজারে জমা হয়। সাইডবার থেকে Fees ও Accounting দেখুন।',
      },
      {
        titleEn: '2-Minute Guide Always Available',
        titleBn: '২ মিনিটের গাইড সবসময় সাথে',
        bodyEn: 'Use the 2-Minute Guide button in the top bar for quick help on receipts, vouchers, and cash close.',
        bodyBn: 'রশিদ, ভাউচার ও ক্যাশ ক্লোজ সম্পর্কে দ্রুত জানতে ২ মিনিটের গাইড বাটন ব্যবহার করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'HR_MANAGER',
    slug: 'hr',
    labelEn: 'HR & Payroll',
    labelBn: 'এইচআর ও বেতন',
    taglineEn: 'Employee contracts, leave approvals, payroll runs, incentives & payout PINs.',
    taglineBn: 'কর্মচারী চুক্তি, ছুটি অনুমোদন, মাসিক বেতন, ভাতা ও পে-আউট পিন।',
    accentClass: 'border-rose-300 dark:border-rose-800 bg-rose-50/70 dark:bg-rose-950/30',
    guideStepsEn: [
      'Choose HR & Payroll, Sign In or Sign Up, and complete 2FA (000000 in Demo Mode).',
      'Open HR & Payroll from the sidebar to create employment contracts and configure leave types.',
      'Review and approve pending staff leave requests and manage one-time incentives.',
      'Generate monthly payroll runs, verify net payables, and reset locked employee payout PINs.',
      'Sign Out when finished.'
    ],
    guideStepsBn: [
      'এইচআর ও বেতন রোলে সাইন ইন করে 000000 দিয়ে 2FA সম্পন্ন করুন।',
      'সাইডবার থেকে HR & Payroll খুলে কর্মচারীদের চুক্তি ও ছুটির ধরন সেট করুন।',
      'স্টাফদের ছুটির আবেদন অনুমোদন করুন এবং উৎসাহ ভাতা যুক্ত করুন।',
      'মাসিক বেতন (Payroll Run) তৈরি করুন এবং প্রয়োজনে কর্মচারীদের পিন রিসেট করুন।',
      'কাজ শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'HR & Payroll Command Center',
        titleBn: 'এইচআর ও বেতন কেন্দ্র',
        bodyEn: 'Manage staff contracts, leave balances, payroll generation, and PIN-protected disbursements from HR & Payroll.',
        bodyBn: 'কর্মচারী চুক্তি, ছুটি, বেতন এবং পিন-সুরক্ষিত পেমেন্ট এখান থেকেই পরিচালনা করুন।',
      },
      {
        titleEn: 'Check the 2-Minute Guide',
        titleBn: '২ মিনিটের গাইড দেখুন',
        bodyEn: 'Click the 2-Minute Guide button at the top anytime to review HR workflows.',
        bodyBn: 'এইচআর কাজের সহজ ধাপগুলো দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'BRANCH_ADMIN',
    slug: 'branch-admin',
    labelEn: 'Branch Admin',
    labelBn: 'শাখা অ্যাডমিন',
    taglineEn: 'Branch admissions, student lifecycle, academics, attendance & user accounts.',
    taglineBn: 'শাখার ভর্তি, শিক্ষার্থী প্রমোশন/টিসি, একাডেমিক্স ও ইউজার অ্যাকাউন্ট।',
    accentClass: 'border-cyan-300 dark:border-cyan-800 bg-cyan-50/70 dark:bg-cyan-950/30',
    guideStepsEn: [
      'Sign In under Branch Admin and verify 2FA (000000 in Demo Mode).',
      'Manage Classes, Shifts, Sections, and Subjects in Academics & Structure.',
      'Process applications in Admissions, bulk CSV imports in Lifecycle & Import, and attendance corrections.',
      'Create branch Teacher, Student, Guardian, or Staff accounts with 2FA QR codes in Admin Settings.',
      'Sign Out to return to the Role Selector.'
    ],
    guideStepsBn: [
      'শাখা অ্যাডমিন হিসেবে সাইন ইন ও 2FA যাচাই করুন।',
      'Academics-এ শ্রেণি, শিফট ও শাখা এবং Admissions-এ ভর্তি কার্যক্রম পরিচালনা করুন।',
      'Lifecycle-এ প্রমোশন/টিসি ও CSV ইমপোর্ট এবং Admin Settings-এ নতুন ইউজার তৈরি করুন।',
      'শাখার ফলাফল যাচাই ও রুটিন পরিচালনা করুন।',
      'কাজ শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Branch Operations Dashboard',
        titleBn: 'শাখা পরিচালনা ড্যাশবোর্ড',
        bodyEn: 'You control everything inside your assigned branch: admissions, students, attendance approvals, and staff.',
        bodyBn: 'আপনার নির্ধারিত শাখার ভর্তি, শিক্ষার্থী, উপস্থিতি অনুমোদন এবং ইউজার পরিচালনা এখান থেকেই করুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button in the top bar anytime for quick instructions.',
        bodyBn: 'যেকোনো সময় নির্দেশনা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'INSTITUTION_ADMIN',
    slug: 'org-admin',
    labelEn: 'Organization Admin',
    labelBn: 'প্রতিষ্ঠান অ্যাডমিন',
    taglineEn: 'Multi-branch academics, result publishing, finance approvals & consolidated reports.',
    taglineBn: 'বহু-শাখার একাডেমিক্স, ফলাফল প্রকাশ, আর্থিক অনুমোদন ও সমন্বিত রিপোর্ট।',
    accentClass: 'border-violet-300 dark:border-violet-800 bg-violet-50/70 dark:bg-violet-950/30',
    guideStepsEn: [
      'Sign In under Organization Admin with 2FA (000000 in Demo Mode).',
      'Switch branches in the top header to oversee multiple campuses from one dashboard.',
      'Approve and publish verified exam results, manage institution-wide notices, and audit finances.',
      'Create role accounts and configure licensed modules in Admin Settings.',
      'Sign Out when done.'
    ],
    guideStepsBn: [
      'প্রতিষ্ঠান অ্যাডমিন হিসেবে সাইন ইন ও 2FA সম্পন্ন করুন।',
      'উপরের ব্রাঞ্চ সিলেক্টর দিয়ে একাধিক শাখার অবস্থা একসাথে দেখুন।',
      'যাচাইকৃত পরীক্ষার ফলাফল প্রকাশ করুন, নোটিশ পাঠান এবং আর্থিক রিপোর্ট দেখুন।',
      'Admin Settings থেকে ইউজার ও মডিউল পরিচালনা করুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Multi-Branch Organization Control',
        titleBn: 'বহু-শাখা প্রতিষ্ঠান নিয়ন্ত্রণ',
        bodyEn: 'Use the branch selector in the header to inspect KPIs, publish results, and review reports across campuses.',
        bodyBn: 'হেডারের শাখা সিলেক্টর ব্যবহার করে সব ক্যাম্পাসের কেপিআই ও রিপোর্ট দেখুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button anytime to review workflows for all 10 roles.',
        bodyBn: 'সব রোলের কাজের নিয়ম দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'OWNER',
    slug: 'owner',
    labelEn: 'Owner / Founder',
    labelBn: 'প্রতিষ্ঠাতা / মালিক',
    taglineEn: 'Executive KPIs, financial surplus, branch creation, Security Vault & dual approvals.',
    taglineBn: 'নির্বাহী কেপিআই, নিট উদ্বৃত্ত, শাখা তৈরি, সিকিউরিটি ভল্ট ও চূড়ান্ত অনুমোদন।',
    accentClass: 'border-teal-300 dark:border-teal-800 bg-teal-50/70 dark:bg-teal-950/30',
    guideStepsEn: [
      'Sign In under Owner / Founder and complete 2FA (000000 in Demo Mode).',
      'Inspect live Student Occupancy, Attendance Rate, Fee Collection, and Net Surplus on Dashboard.',
      'Open Branches to add new 4-letter campuses and Reports & Charts for financial exports.',
      'Open Security Vault to verify the tamper-evident audit hash chain and review sensitive logs.',
      'Sign Out to return to the Role Selector.'
    ],
    guideStepsBn: [
      'প্রতিষ্ঠাতা / মালিক রোলে সাইন ইন ও 2FA যাচাই করুন।',
      'ড্যাশবোর্ডে আসন সংখ্যা, উপস্থিতি, ফি আদায় ও নিট উদ্বৃত্ত দেখুন।',
      'Branches থেকে নতুন শাখা তৈরি এবং Security Vault থেকে অডিট লগের নিরাপত্তা যাচাই করুন।',
      'Reports থেকে আর্থিক বিবরণী দেখুন এবং শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Founder & Executive Oversight',
        titleBn: 'প্রতিষ্ঠাতার নির্বাহী ড্যাশবোর্ড',
        bodyEn: 'Monitor real-time institution health, branch expansion, maker-checker approvals, and the tamper-evident Security Vault.',
        bodyBn: 'প্রতিষ্ঠানের আর্থিক অবস্থা, নতুন শাখা এবং সিকিউরিটি ভল্ট এখান থেকে তদারকি করুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button in the top bar whenever you want a quick tour of any role.',
        bodyBn: 'যেকোনো রোলের নির্দেশনা দেখতে উপরের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'STAFF',
    slug: 'staff',
    labelEn: 'Staff & Transport',
    labelBn: 'স্টাফ ও পরিবহন',
    taglineEn: 'Bus fleet, drivers, route stops, student assignments & fuel expense vouchers.',
    taglineBn: 'বাস, চালক, রুট ও স্টপেজ, শিক্ষার্থী আসন বরাদ্দ ও জ্বালানি খরচ।',
    accentClass: 'border-orange-300 dark:border-orange-800 bg-orange-50/70 dark:bg-orange-950/30',
    guideStepsEn: [
      'Select Staff & Transport, Sign In or Sign Up, and complete 2FA (000000 in Demo Mode).',
      'Open Transport from the sidebar to manage buses, drivers, and route stops.',
      'Assign students to routes (seat capacity is automatically enforced) and record fuel/maintenance expenses.',
      'Check Employee & General Notices on Notices & Portal, then Sign Out.'
    ],
    guideStepsBn: [
      'স্টাফ ও পরিবহন রোলে সাইন ইন করে 000000 দিয়ে 2FA সম্পন্ন করুন।',
      'সাইডবার থেকে Transport খুলে বাস, চালক ও রুট পরিচালনা করুন।',
      'শিক্ষার্থীদের বাসের আসন বরাদ্দ দিন এবং জ্বালানি/মেরামত খরচ এন্ট্রি করুন।',
      'অফিস নোটিশ পড়ুন এবং কাজ শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Staff & Transport Operations',
        titleBn: 'স্টাফ ও পরিবহন ওয়ার্কস্পেস',
        bodyEn: 'Use Transport in the sidebar to manage vehicles, drivers, routes, and vehicle expenses.',
        bodyBn: 'গাড়ি, চালক, রুট ও খরচ পরিচালনা করতে সাইডবার থেকে Transport ব্যবহার করুন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button in the header for a quick summary of all steps.',
        bodyBn: 'সব ধাপের সংক্ষিপ্ত গাইড দেখতে হেডারের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
  {
    roleCode: 'SUPER_ADMIN',
    slug: 'super-admin',
    labelEn: 'Super Admin (Creator)',
    labelBn: 'সুপার অ্যাডমিন (নির্মাতা)',
    taglineEn: 'No-code 10-role × 115-feature matrix, ECDSA Policy Lock, branches & diagnostics.',
    taglineBn: '১০টি রোলের ১১৫টি ফিচার সুইচ, ইসিডিএসএ পলিসি লক, শাখা ও ডায়াগনস্টিকস।',
    accentClass: 'border-blue-400 dark:border-blue-700 bg-blue-50/80 dark:bg-blue-950/40',
    guideStepsEn: [
      'Select Super Admin (Creator) and Sign In with 2FA (000000 in Demo Mode).',
      'Open Super Admin from the sidebar to access the No-Code Configurator across all 10 roles.',
      'Toggle any feature ON/OFF per role (for example, turn off Parent Results or Pay Fees, or toggle Self Sign-Up & 2FA).',
      'Click Lock & Sign Policy (ECDSA) to cryptographically lock disabled features at both UI and API — and flip any switch back ON in 1 click whenever needed.',
      'Monitor System Diagnostics, Branches, Sync, and Security Vault, then Sign Out.'
    ],
    guideStepsBn: [
      'সুপার অ্যাডমিন (নির্মাতা) রোলে সাইন ইন ও 2FA যাচাই করুন।',
      'সাইডবার থেকে Super Admin খুলে ১০টি রোলের ১১৫টি ফিচার সুইচ নিয়ন্ত্রণ করুন।',
      'যেকোনো রোলের ফিচার (যেমন অভিভাবকের ফলাফল, ফি পেমেন্ট, সাইন-আপ বা 2FA) কোড ছাড়াই চালু বা বন্ধ করুন।',
      'Lock & Sign Policy ক্লিক করে বন্ধ ফিচারগুলো নিরাপদে লক করুন — প্রয়োজনে ১ ক্লিকেই আবার চালু করতে পারবেন।',
      'System Diagnostics ও Security Vault পর্যবেক্ষণ করে শেষে Sign Out করুন।'
    ],
    tourSteps: [
      {
        titleEn: 'Product Creator Control Plane',
        titleBn: 'প্রোডাক্ট নির্মাতার কন্ট্রোল প্লেন',
        bodyEn: 'From Super Admin you can enable/disable 115 features across all 10 roles and cryptographically lock policies with zero code changes.',
        bodyBn: 'Super Admin থেকে কোড ছাড়াই ১০টি রোলের ১১৫টি ফিচার চালু/বন্ধ ও ইসিডিএসএ লক করতে পারবেন।',
      },
      {
        titleEn: '2-Minute Guide',
        titleBn: '২ মিনিটের গাইড',
        bodyEn: 'Click the 2-Minute Guide button anytime to review how every role experiences your configuration.',
        bodyBn: 'প্রতিটি রোলের কাজের ধরন দেখতে হেডারের ২ মিনিটের গাইড বাটনে ক্লিক করুন।',
        targetTestId: 'two-minute-guide-btn',
      },
    ],
  },
];

export function findRolePortalBySlug(slug?: string): RolePortalMeta | undefined {
  if (!slug) return undefined;
  return ROLE_PORTALS.find((r) => r.slug === slug.toLowerCase());
}

export function findRolePortalByCode(roleCode?: string): RolePortalMeta {
  if (!roleCode) return ROLE_PORTALS[0];
  return (
    ROLE_PORTALS.find((r) => r.roleCode.toUpperCase() === roleCode.toUpperCase()) ?? ROLE_PORTALS[0]
  );
}
