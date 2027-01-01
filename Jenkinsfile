// Every check lives in build/ci.ps1, so a terminal run and a Jenkins run do the same work.
pipeline {
    agent none

    options {
        // A new push makes the running build of its branch pointless. Every build of main finishes.
        disableConcurrentBuilds(abortPrevious: env.BRANCH_NAME != 'main')
        // This counts the time in the queue too, so it only stops a build that hangs. Each stage limits its own work.
        timeout(time: 12, unit: 'HOURS')
        buildDiscarder(logRotator(numToKeepStr: '30', artifactNumToKeepStr: '5'))
    }

    stages {
        stage('Checks') {
            // Side by side, so the fast checks report while the Android lane builds or waits for the virtual phone.
            parallel {
                stage('Fast checks') {
                    agent { label 'windows-build' }
                    steps {
                        // As an option of this stage, the limit would also count the wait for a free executor.
                        timeout(time: 20, unit: 'MINUTES') {
                            powershell './build/ci.ps1 -Suite fast; exit $LASTEXITCODE'
                        }
                    }
                    post {
                        always {
                            // First, because junit stops this block when there is no report, and the logs are needed most then.
                            archiveArtifacts artifacts: 'artifacts/fast/**', allowEmptyArchive: true
                            junit testResults: 'artifacts/fast/*.junit.xml', allowEmptyResults: false
                        }
                    }
                }

                // No agent here: a build that held an executor while it waits for its turn would keep the fast checks of every
                // other branch waiting too. Only one build does Android work at a time, which leaves the other executor free.
                stage('Android') {
                    stages {
                        stage('Look for app changes') {
                            agent { label 'windows-build' }
                            steps {
                                script {
                                    // Any error counts as a change, so the Android work is only skipped when that is certain.
                                    androidNeeded = env.BRANCH_NAME == 'main' ||
                                        powershell(returnStatus: true, script: './build/check-docs-only.ps1; exit $LASTEXITCODE') != 0
                                }
                            }
                        }

                        stage('Android build') {
                            when { expression { androidNeeded } }
                            steps {
                                script {
                                    runInTurn('-Suite android', 45, {}) {
                                        archiveArtifacts artifacts: 'artifacts/android/**', allowEmptyArchive: true
                                        stash name: 'android-package', includes: 'artifacts/android/*-Signed.apk', allowEmpty: true
                                    }
                                }
                            }
                        }

                        stage('Android end-to-end') {
                            when { expression { androidNeeded } }
                            steps {
                                script {
                                    def unpack = { unstash 'android-package' }
                                    runInTurn('-Suite e2e -Package artifacts/android/*-Signed.apk', 30, unpack) {
                                        // First, because junit stops this block when there is no report, and the logs are needed most then.
                                        archiveArtifacts artifacts: 'artifacts/e2e/**', excludes: '**/*.apk', allowEmptyArchive: true
                                        junit testResults: 'artifacts/e2e/*.junit.xml', allowEmptyResults: false
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

// Runs a suite as soon as no other run has the virtual phone. Between two tries the executor is free for other builds.
def runInTurn(String arguments, int minutes, Closure prepare, Closure keepReports) {
    def phoneBusy = 75 // The exit code of build/ci.ps1 when another run has the phone.
    def result = phoneBusy
    def preparedWorkspace = null
    while (result == phoneBusy) {
        node('android-emulator') {
            if (preparedWorkspace != env.WORKSPACE) {
                checkout scm
                prepare()
                preparedWorkspace = env.WORKSPACE
            }
            result = null // Stays null when the time runs out, so that the reports are still kept.
            try {
                timeout(time: minutes, unit: 'MINUTES') {
                    result = powershell returnStatus: true, script: "./build/ci.ps1 ${arguments} -LockMinutes 0; exit \$LASTEXITCODE"
                }
            }
            finally {
                if (result != phoneBusy) { keepReports() }
            }
        }
        if (result == phoneBusy) { sleep time: 1, unit: 'MINUTES' }
    }
    if (result != 0) { error "build/ci.ps1 ${arguments} failed with exit code ${result}." }
}
